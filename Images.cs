using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// RichTextBox serializes deleted elements to XAML for undo. Only the stable
// token belongs there. Build the interactive visual tree when it is displayed.
partial class CornerNote {
    bool pickingImage;
    RichTextBox previewOwner;
    static bool ImageError(Exception ex) {
        return ex is IOException || ex is FormatException || ex is NotSupportedException ||
            ex is UnauthorizedAccessException || ex is ArgumentException || ex is ExternalException ||
            ex is InvalidOperationException || ex is InvalidDataException;
    }

    void SetupImages() {
        body.TextChanged+=delegate(object sender,TextChangedEventArgs e) {
            if(e.UndoAction!=UndoAction.Undo && e.UndoAction!=UndoAction.Redo)return;
            foreach(var p in Paragraphs(body.Document))
                foreach(var item in p.Inlines.OfType<InlineUIContainer>()) {
                    var host=item.Child as ContentControl;
                    if(IsTask(host))WireTask(host,body);
                    else if(host!=null)RebuildPhoto(host);
                }
        };
        Part<Button>("addImage").Click+=delegate {PickPhotos();};
        Part<Button>("closePhoto").Click+=delegate {ClosePhoto();};
        Part<Button>("photoZoom").Click+=delegate {ZoomPhoto();};
        Part<Image>("fullPhoto").MouseLeftButtonDown+=delegate {ZoomPhoto();};
        Part<Button>("copyPhoto").Click+=delegate {CopyBitmap((BitmapSource)Part<Image>("fullPhoto").Source);};
        body.AllowDrop=true;
        body.AddHandler(DragDrop.PreviewDragOverEvent,new DragEventHandler(PhotoDrag),true);
        body.AddHandler(DragDrop.PreviewDropEvent,new DragEventHandler(PhotoDrag),true);
        foreach (TextBoxBase input in new TextBoxBase[]{body,title}) {
            CommandManager.AddPreviewCanExecuteHandler(input,delegate(object s,CanExecuteRoutedEventArgs e){
                if(e.Command!=ApplicationCommands.Paste || body.IsReadOnly)return;
                try {
                    if(Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()){e.CanExecute=true;e.Handled=true;}
                } catch(ExternalException) {}
            });
            CommandManager.AddPreviewExecutedHandler(input,delegate(object s,ExecutedRoutedEventArgs e){
                if(body.IsReadOnly)return;
                if(e.Command==ApplicationCommands.Paste) e.Handled=PasteClipboard(false);
                else if(s==body && (e.Command==ApplicationCommands.Copy || e.Command==ApplicationCommands.Cut))
                    e.Handled=CopySelectedPhoto(e.Command==ApplicationCommands.Cut);
            });
        }
    }

    void PickPhotos() {
        if(body.IsReadOnly || pickingImage)return;
        var dialog=new Microsoft.Win32.OpenFileDialog {Title="Insert images",Multiselect=true,
            Filter="Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff"};
        pickingImage=true;
        try {
            if(dialog.ShowDialog(window)==true) ImportFiles(dialog.FileNames);
        } finally {pickingImage=false;body.Focus();}
    }

    void PhotoDrag(object sender,DragEventArgs e) {
        if (body.IsReadOnly || !e.Data.GetDataPresent(DataFormats.FileDrop))return;
        e.Handled=true;
        e.Effects=DragDropEffects.Copy;
        if(e.RoutedEvent!=DragDrop.PreviewDropEvent)return;
        var pos=body.GetPositionFromPoint(e.GetPosition(body),true);
        if(pos!=null)body.CaretPosition=pos;
        ImportFiles((string[])e.Data.GetData(DataFormats.FileDrop));
    }

    void ImportFiles(string[] files) {
        var photos=new List<Photo>();
        foreach(string file in files) {
            try {
                using(var stream=File.OpenRead(file)) photos.Add(StorePhoto(DecodePhoto(stream,0)));
            } catch(Exception ex) {if(!ImageError(ex))throw;}
        }
        if(photos.Count!=0)InsertPhotos(photos);
        if(photos.Count<files.Length)stamp.Text="Could not import "+(files.Length-photos.Count)+" image(s)";
    }

    bool PasteClipboard(bool plain) {
        try {return PasteData(Clipboard.GetDataObject(),plain);}
        catch(Exception ex) {
            if(!ImageError(ex))throw;
            stamp.Text="Could not paste · try again";
            return true;
        }
    }
    bool PasteData(IDataObject data,bool plain) {
        if(data==null || body.IsReadOnly)return false;
        if(plain || (body.IsKeyboardFocused && data.GetDataPresent(DataFormats.UnicodeText) &&
                !data.GetDataPresent(MixedFormat,false) && TaskMarkers.IsMatch((string)data.GetData(DataFormats.UnicodeText)))) {
            if(data.GetDataPresent(DataFormats.UnicodeText)) {
                var pasted=(string)data.GetData(DataFormats.UnicodeText);
                body.BeginChange();
                try {
                    body.Selection.Text=pasted;
                    body.CaretPosition=body.Selection.End;
                    if(TaskMarkers.IsMatch(pasted))ExpandTasks(body.Document,body);
                } finally {body.EndChange();}
            }
            return true;
        }
        if(body.IsKeyboardFocused && data.GetDataPresent(MixedFormat,false)) {
            var bytes=data.GetData(MixedFormat,false) as MemoryStream;
            if(bytes==null)return false;
            body.BeginChange();
            try {
                bytes.Position=0;
                body.Selection.Load(bytes,DataFormats.Rtf);
                ExpandPhotos(body.Document,body);
                body.CaretPosition=body.Selection.End;
            } finally {body.EndChange();}
            return true;
        }
        if(data.GetDataPresent(DataFormats.FileDrop)) {
            ImportFiles((string[])data.GetData(DataFormats.FileDrop));
            return true;
        }
        if(data.GetDataPresent(DataFormats.Bitmap)) {
            var bitmap=data.GetData(DataFormats.Bitmap) as BitmapSource;
            if(bitmap!=null){InsertPhotos(new[]{StorePhoto(bitmap)});return true;}
        }
        if(body.IsKeyboardFocused && data.GetDataPresent(DataFormats.UnicodeText))
            return PasteUrl(data.GetData(DataFormats.UnicodeText) as string);
        return false;
    }

    void InsertPhotos(IEnumerable<Photo> photos) {
        if(body.IsReadOnly)return;
        body.Focus();
        body.BeginChange();
        try {
            if(!body.Selection.IsEmpty)body.Selection.Text="";
            var p=body.CaretPosition.Paragraph;
            if(p!=null && new TextRange(p.ContentStart,body.CaretPosition).Text.Length!=0)
                EditingCommands.EnterParagraphBreak.Execute(null,body);
            foreach(var photo in photos) {
                var item=AddPhoto(photo,body.CaretPosition,body);
                body.CaretPosition=item.ElementEnd;
                EditingCommands.EnterParagraphBreak.Execute(null,body);
            }
        } finally {body.EndChange();}
        if(body.CaretPosition.Paragraph!=null)body.CaretPosition.Paragraph.BringIntoView();
    }

    InlineUIContainer AddPhoto(Photo photo,TextPointer at,RichTextBox editor) {
        var host=new ContentControl {Tag=photo.Token,Focusable=false};
        var item=new InlineUIContainer(host,at);
        BuildFrame(host,item,photo,editor);
        return item;
    }
    static Grid ImageFrame(ContentControl host) {
        return host.Template==null?null:host.Template.FindName("imageFrame",host) as Grid;
    }
    void RebuildPhoto(ContentControl host) {
        var item=host.Parent as InlineUIContainer;
        if(item==null || !(host.Tag is string))return;
        var match=PhotoRef.Match((string)host.Tag);
        if(!match.Success)return;
        var frame=ImageFrame(host);
        if(frame!=null && frame.Tag is Photo)return;
        var photo=new Photo {FileName=match.Groups[1].Value,Width=int.Parse(match.Groups[2].Value)};
        try {photo.Source=ReadPhoto(photo.FileName,1600);}
        catch(Exception ex){if(!ImageError(ex))throw;}
        BuildFrame(host,item,photo,body);
    }
    void BuildFrame(ContentControl host,InlineUIContainer item,Photo photo,RichTextBox editor) {
        host.Template=(ControlTemplate)window.Resources["photoTemplate"];
        host.ApplyTemplate();
        var frame=ImageFrame(host);
        frame.Tag=photo;
        Action layout=delegate {
            double available=Math.Max(48,editor.ActualWidth-42);
            frame.Width=photo.Width==0 ? available : Math.Min(available,photo.Width);
        };
        SizeChangedEventHandler resized=delegate {layout();};
        frame.Loaded+=delegate {layout();editor.SizeChanged+=resized;};
        frame.Unloaded+=delegate {editor.SizeChanged-=resized;};
        layout();
        var menu=new ContextMenu();
        StyleMenu(menu);
        frame.ContextMenu=menu;
        frame.ContextMenuOpening+=delegate(object sender,ContextMenuEventArgs e){
            menu.IsOpen=true;
            e.Handled=true;
        };
        menu.PlacementTarget=frame;
        menu.Placement=PlacementMode.MousePoint;
        frame.PreviewMouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            if(GripHit(frame))return;
            editor.Focus();
            editor.Selection.Select(item.ElementStart,item.ElementEnd);
            if(e.ClickCount>=2 && photo.Source!=null)OpenPhoto(photo,editor);
            e.Handled=true;
        };
        bool editable=editor==body;
        if(photo.Source==null) {
            var missing=new TextBlock {Text="Image unavailable",Padding=new Thickness(8)};
            missing.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
            frame.Children.Add(missing);
        } else {
            var picture=new Image {Source=photo.Source,Stretch=Stretch.Uniform,Cursor=Cursors.Hand,
                ToolTip="Double-click to preview · Right-click for options"};
            RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.HighQuality);
            frame.Children.Add(picture);
            ActionItem(menu,"Preview     Space",delegate {OpenPhoto(photo,editor);});
            ActionItem(menu,"Copy image",delegate {CopyPhoto(photo);});
            if(editable) {
                menu.Items.Add(new Separator());
                Action<int> resize=delegate(int width){
                    if(editor.IsReadOnly)return;
                    photo.Width=width;host.Tag=photo.Token;layout();Changed(body,null);
                };
                ActionItem(menu,"Small",delegate {resize(180);});
                ActionItem(menu,"Medium",delegate {resize(360);});
                ActionItem(menu,"Fit to width",delegate {resize(0);});
                var grip=new Thumb {Width=22,Height=22,Cursor=Cursors.SizeNWSE,
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
                    Template=(ControlTemplate)window.Resources["imageGrip"],Opacity=0,ToolTip="Drag to resize"};
                frame.Children.Add(grip);
                frame.MouseEnter+=delegate {if(!editor.IsReadOnly)grip.Opacity=1;};
                frame.MouseLeave+=delegate {if(!grip.IsDragging)grip.Opacity=0;};
                grip.DragDelta+=delegate(object s,DragDeltaEventArgs e) {
                    if(!editor.IsReadOnly)frame.Width=Math.Max(64,Math.Min(Math.Min(9999,editor.ActualWidth-42),frame.ActualWidth+e.HorizontalChange));
                };
                grip.DragCompleted+=delegate(object s,DragCompletedEventArgs e) {
                    if(!e.Canceled)resize((int)Math.Round(frame.Width));else layout();
                    if(!frame.IsMouseOver)grip.Opacity=0;
                };
            }
        }
        if(editable) {
            ActionItem(menu,"Remove image",delegate {
                if(!editor.IsReadOnly){editor.Focus();editor.Selection.Select(item.ElementStart,item.ElementEnd);editor.Selection.Text="";}
            });
        }
        menu.Opened+=delegate {
            foreach(var entry in menu.Items.OfType<MenuItem>())
                entry.IsEnabled=!editor.IsReadOnly || (string)entry.Header=="Copy image" || (string)entry.Header=="Preview";
        };
    }
    static bool GripHit(Grid frame) {
        return frame.Children.OfType<Thumb>().Any(t=>t.IsMouseOver);
    }

    static Photo SelectedPhoto(RichTextBox editor) {
        var selection=editor.Selection;
        if(selection.IsEmpty || selection.Start.Paragraph!=selection.End.Paragraph)return null;
        Photo result=null;
        for(var pos=selection.Start;pos!=null && pos.CompareTo(selection.End)<0;
            pos=pos.GetNextContextPosition(LogicalDirection.Forward)) {
            var kind=pos.GetPointerContext(LogicalDirection.Forward);
            if(kind==TextPointerContext.Text)return null;
            if(kind!=TextPointerContext.EmbeddedElement)continue;
            var host=pos.GetAdjacentElement(LogicalDirection.Forward) as ContentControl;
            var frame=host==null?null:ImageFrame(host);
            if(result!=null || frame==null)return null;
            result=frame.Tag as Photo;
        }
        return result;
    }
    const string MixedFormat="CornerNote.MixedSelection.1";
    DataObject MixedSelection() {
        var copy=ForStorage(body.Document,body.Selection);
        if(copy==body.Document)return null;
        var data=new DataObject();
        data.SetText(PhotoRef.Replace(PlainText(copy),"[Image]"));
        var rich=new MemoryStream();
        new TextRange(copy.ContentStart,copy.ContentEnd).Save(rich,DataFormats.Rtf);
        rich.Position=0;
        data.SetData(MixedFormat,rich,false);
        return data;
    }
    bool CopySelectedPhoto(bool cut) {
        if(body.Selection.IsEmpty)return false;
        var photo=SelectedPhoto(body);
        try {
            if(photo==null) {
                var data=MixedSelection();
                if(data==null)return false;
                Clipboard.SetDataObject(data,true);
            } else if(!CopyPhoto(photo))return true;
            if(cut && !body.IsReadOnly)body.Selection.Text="";
        } catch(Exception ex) {
            if(!ImageError(ex))throw;
            stamp.Text="Could not copy selection";
        }
        return true;
    }
    bool CopyPhoto(Photo photo) {
        try {return CopyBitmap(ReadPhoto(photo.FileName,0));}
        catch(Exception ex){if(!ImageError(ex))throw;stamp.Text="Could not copy image";return false;}
    }
    bool CopyBitmap(BitmapSource bitmap) {
        try {Clipboard.SetImage(bitmap);return true;}
        catch(ExternalException){stamp.Text="Clipboard unavailable";return false;}
    }
    void OpenPhoto(Photo photo,RichTextBox owner) {
        try {
            var source=ReadPhoto(photo.FileName,0);
            previewOwner=owner;
            Part<Image>("fullPhoto").Source=source;
            Part<TextBlock>("photoSize").Text=source.PixelWidth+" × "+source.PixelHeight;
            SetZoom(false);
            Part<Border>("photoViewer").Visibility=Visibility.Visible;
            Part<Button>("closePhoto").Focus();
        } catch(Exception ex){if(!ImageError(ex))throw;stamp.Text="Image unavailable";}
    }
    void ZoomPhoto(){SetZoom(Part<Image>("fullPhoto").Stretch==Stretch.Uniform);}
    void SetZoom(bool actual) {
        var scroll=Part<ScrollViewer>("photoScroll");
        var picture=Part<Image>("fullPhoto");
        var source=(BitmapSource)picture.Source;
        scroll.HorizontalScrollBarVisibility=scroll.VerticalScrollBarVisibility=actual?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
        picture.Stretch=actual?Stretch.Fill:Stretch.Uniform;
        picture.Width=actual?source.PixelWidth:double.NaN;
        picture.Height=actual?source.PixelHeight:double.NaN;
        Part<Button>("photoZoom").Content=actual?"Fit":"100%";
        scroll.ScrollToHome();
    }
    void ClosePhoto() {
        if(previewOwner==null)return;
        Part<Border>("photoViewer").Visibility=Visibility.Collapsed;
        Part<Image>("fullPhoto").Source=null;
        previewOwner.Focus();
        previewOwner=null;
    }
}
