using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

partial class CornerNote {
    DateTimeOffset openedTime,editTime;
    bool revisionPending;
    string visit;
    void BeginVisit() {
        openedTime=DateTimeOffset.Now;
        visit=openedTime.UtcDateTime.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N");
        revisionPending=false;
    }
    void SaveRevision(FlowDocument stored) {
        string folder=path+".history";
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,visit+".rev"), temp=file+".tmp";
        using(var writer=new BinaryWriter(File.Create(temp))) {
            writer.Write(openedTime.UtcDateTime.Ticks); writer.Write(editTime.UtcDateTime.Ticks);
            writer.Write(title.Text);
            new TextRange(stored.ContentStart,stored.ContentEnd).Save(writer.BaseStream,DataFormats.Rtf);
        }
        if(File.Exists(file)) File.Replace(temp,file,null); else File.Move(temp,file);
        revisionPending=false;
    }
    static string LocalTime(long ticks) {
        return new DateTime(ticks,DateTimeKind.Utc).ToLocalTime().ToString("MMM d, yyyy · h:mm:ss tt");
    }
    void SetupHistory() {
        Part<Button>("historyBack").Click+=delegate {CloseHistory();};
        Part<ListBox>("revisionList").SelectionChanged+=delegate {PreviewRevision();};
        Part<Button>("restoreRevision").Click+=delegate {
            if(current==null || current.Deleted)return;
            var preview=Part<RichTextBox>("revisionBody");
            var doc=new FlowDocument {PagePadding=new Thickness(0)};
            try {
                var stored=ForStorage(preview.Document);
                using(var data=new MemoryStream()) {
                    new TextRange(stored.ContentStart,stored.ContentEnd).Save(data,DataFormats.Rtf);
                    data.Position=0;
                    new TextRange(doc.ContentStart,doc.ContentEnd).Load(data,DataFormats.Rtf);
                }
                ExpandPhotos(doc,body);
            } catch(IOException) { Part<Button>("restoreRevision").Content="Restore failed"; return; }
            BeginVisit();
            body.Document=doc;
            LoadTitle(Part<TextBlock>("revisionTitle").Text);
            dirty=revisionPending=true;editTime=DateTimeOffset.Now;
            if(Flush())CloseHistory();
        };
    }
    readonly System.Collections.Generic.List<UIElement> coveredEditor=new System.Collections.Generic.List<UIElement>();
    void HistoryVisible(bool visible) {
        var layer=Part<Border>("historyLayer");
        if(visible) {
            foreach(UIElement child in Part<Grid>("noteSurface").Children)
                if(child!=layer && child.Visibility==Visibility.Visible) {
                    coveredEditor.Add(child);
                    child.Visibility=Visibility.Hidden;
                }
        } else {
            foreach(var child in coveredEditor) child.Visibility=Visibility.Visible;
            coveredEditor.Clear();
        }
        var view=Part<DockPanel>("revisionPage");
        view.RenderTransform=Transform.Identity;
        if(visible && SystemParameters.ClientAreaAnimation) {
            var slide=new TranslateTransform();
            view.RenderTransform=slide;
            var duration=TimeSpan.FromMilliseconds(150);
            var ease=new System.Windows.Media.Animation.QuadraticEase {EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut};
            slide.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(6,0,duration){EasingFunction=ease});
        }
        layer.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
    }
    void CloseHistory() {HistoryVisible(false);Part<RichTextBox>("revisionBody").Document=new FlowDocument();body.Focus();}
    void PreviewRevision() {
        var item=Part<ListBox>("revisionList").SelectedItem as ListBoxItem;
        var restore=Part<Button>("restoreRevision");restore.Visibility=Visibility.Collapsed;
        if(item==null)return;
        try {
            using(var reader=new BinaryReader(File.OpenRead((string)item.Tag))) {
                reader.ReadInt64();reader.ReadInt64();
                var heading=reader.ReadString();var doc=new FlowDocument();
                // The WPF RTF loader may seek to offset zero. Give it only the body.
                using(var payload=new MemoryStream()) {
                    reader.BaseStream.CopyTo(payload);
                    payload.Position=0;
                    new TextRange(doc.ContentStart,doc.ContentEnd).Load(payload,DataFormats.Rtf);
                }
                Part<TextBlock>("revisionTitle").Text=heading;
                ExpandPhotos(doc,Part<RichTextBox>("revisionBody"));
                Part<RichTextBox>("revisionBody").Document=doc;
                if(!current.Deleted && Part<ListBox>("revisionList").SelectedIndex>0)restore.Visibility=Visibility.Visible;
            }
        } catch(IOException){Part<TextBlock>("revisionTitle").Text="Could not read version";Part<RichTextBox>("revisionBody").Document=new FlowDocument();}
    }
    void ShowHistory() {
        if(current==null || !Flush())return;
        var list=Part<ListBox>("revisionList");list.Items.Clear();
        Part<TextBlock>("revisionTitle").Text="No saved revisions yet";
        Part<RichTextBox>("revisionBody").Document=new FlowDocument();
        Part<Button>("restoreRevision").Visibility=Visibility.Collapsed;
        try {
            string folder=path+".history";
            if(Directory.Exists(folder))foreach(string file in Directory.GetFiles(folder,"*.rev").OrderByDescending(s=>s)){
                using(var reader=new BinaryReader(File.OpenRead(file))){
                    var opened=LocalTime(reader.ReadInt64());var edited=LocalTime(reader.ReadInt64());
                    var row=new StackPanel {Margin=new Thickness(4)};
                    row.Children.Add(new TextBlock {Text=edited,FontWeight=FontWeights.SemiBold});
                    var detail=new TextBlock {Text="Opened "+opened,FontSize=11,Margin=new Thickness(0,3,0,0)};
                    detail.SetResourceReference(TextBlock.ForegroundProperty,"Muted");row.Children.Add(detail);
                    if(list.Items.Count==0)row.Children.Add(new TextBlock{Text="Current version",FontSize=12,Margin=new Thickness(0,4,0,0)});
                    list.Items.Add(new ListBoxItem{Content=row,Tag=file});
                }
            }
            if(list.Items.Count>0)list.SelectedIndex=0;
            HistoryVisible(true);
            Part<Button>("historyBack").Focus();
        } catch(IOException){stamp.Text="Could not read version history";}
          catch(UnauthorizedAccessException){stamp.Text="Version history is unavailable";}
    }
}
