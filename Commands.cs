using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class CornerNote {
    readonly List<ListBoxItem> choices=new List<ListBoxItem>();
    readonly ListBox commands=new ListBox {Width=274,MaxHeight=240,BorderThickness=new Thickness(0),
        Focusable=false,Background=Brushes.Transparent};
    readonly Border palette=new Border {CornerRadius=new CornerRadius(10),Padding=new Thickness(4),
        BorderThickness=new Thickness(1),Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Left,
        VerticalAlignment=VerticalAlignment.Top};

    void Choice(string icon,string name,string hint,Action run) {
        var row=new DockPanel();
        var symbol=new TextBlock {Text=icon,Width=32,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,6,0),FontWeight=FontWeights.SemiBold};
        var shortcut=new TextBlock {Text=hint,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
        shortcut.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
        DockPanel.SetDock(shortcut,Dock.Right);
        row.Children.Add(symbol);row.Children.Add(shortcut);row.Children.Add(new TextBlock {Text=name});
        var item=new ListBoxItem {Content=row,Padding=new Thickness(5,7,10,7),Focusable=false,Tag=run};
        System.Windows.Automation.AutomationProperties.SetName(item,name);
        item.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e) {
            e.Handled=true;CommitChoice(item);
        };
        choices.Add(item);
    }
    void SetupCommands() {
        palette.SetResourceReference(Border.BackgroundProperty,"Chrome");
        palette.SetResourceReference(Border.BorderBrushProperty,"Edge");
        commands.SetResourceReference(Control.ForegroundProperty,"Ink");
        ScrollViewer.SetHorizontalScrollBarVisibility(commands,ScrollBarVisibility.Disabled);
        palette.Child=commands;
        Grid.SetColumnSpan(palette,2);
        Part<Grid>("noteSurface").Children.Add(palette);
        Choice("▧","Image","Ctrl+Shift+A",PickPhotos);
        Choice("☑","Checklist","[]",delegate {SetItem(body.CaretPosition.Paragraph,"☐ ");});
        Choice("H1","Heading 1","#",delegate {Heading(1);});
        Choice("H2","Heading 2","##",delegate {Heading(2);});
        Choice("H3","Heading 3","###",delegate {Heading(3);});
        Choice("•","Bulleted list","*",delegate {EditingCommands.ToggleBullets.Execute(null,body);});
        Choice("1.","Numbered list","1.",delegate {EditingCommands.ToggleNumbering.Execute(null,body);});
        Choice("❝","Quote",">",delegate {StyleParagraph(15,FontWeights.Normal,"Segoe UI",true);});
        Choice("<>","Code","Consolas",delegate {StyleParagraph(14,FontWeights.Normal,"Consolas",false);});
        Choice("↗","Link","Ctrl+K",InsertLink);
        Choice("Aa","Body","Ctrl+Shift+0",delegate {Heading(0);});
        body.TextChanged+=delegate(object sender,TextChangedEventArgs e) {
            if(loading || !body.IsKeyboardFocused)return;
            if(palette.IsVisible){ScheduleChoices();return;}
            foreach(var change in e.Changes) {
                if(change.AddedLength<1 || change.AddedLength>5)continue;
                var start=body.Document.ContentStart.GetPositionAtOffset(change.Offset);
                if(start==null)continue;
                var end=start.GetPositionAtOffset(change.AddedLength);
                if(end!=null && new TextRange(start,end).Text=="/"){ScheduleChoices();break;}
            }
        };
        body.LostKeyboardFocus+=delegate {CloseCommands();};
        body.PreviewMouseDown+=delegate {CloseCommands();};
        body.PreviewMouseWheel+=delegate {CloseCommands();};
        window.SizeChanged+=delegate {CloseCommands();};
    }
    void CloseCommands(){palette.Visibility=Visibility.Collapsed;}
    void ScheduleChoices() {
        body.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(UpdateChoices));
    }
    string SlashToken() {
        var p=body.CaretPosition.Paragraph;
        if(p==null || !body.Selection.IsEmpty || body.IsReadOnly || !body.IsKeyboardFocused)return null;
        string token=new TextRange(p.ContentStart,body.CaretPosition).Text;
        if(!token.StartsWith("/") || token.Length>14 || new TextRange(body.CaretPosition,p.ContentEnd).Text.Length!=0)return null;
        for(int i=1;i<token.Length;i++)if(!Char.IsLetterOrDigit(token[i]))return null;
        return token;
    }
    void UpdateChoices() {
        string token=SlashToken();
        if(token==null){CloseCommands();return;}
        commands.Items.Clear();
        foreach(var choice in choices) {
            string name=System.Windows.Automation.AutomationProperties.GetName(choice).Replace(" ","");
            if(name.StartsWith(token.Substring(1),StringComparison.OrdinalIgnoreCase))commands.Items.Add(choice);
        }
        if(commands.Items.Count==0){CloseCommands();return;}
        commands.SelectedIndex=0;
        commands.ScrollIntoView(commands.SelectedItem);
        var surface=Part<Grid>("noteSurface");
        var rect=body.CaretPosition.GetCharacterRect(LogicalDirection.Forward);
        if(rect.IsEmpty){CloseCommands();return;}
        var point=body.TranslatePoint(rect.BottomLeft,surface);
        palette.Margin=new Thickness(0);
        if(!palette.IsVisible)SoftReveal(palette,.93);
        palette.Visibility=Visibility.Visible;
        palette.Measure(surface.RenderSize);
        var size=palette.DesiredSize;
        double y=point.Y+5;
        if(y+size.Height+12>surface.ActualHeight)y=point.Y-rect.Height-5-size.Height;
        palette.Margin=new Thickness(Math.Max(8,Math.Min(point.X,surface.ActualWidth-size.Width-10)),Math.Max(8,y),0,0);
    }
    void CommitChoice(ListBoxItem choice) {
        var token=SlashToken();
        CloseCommands();
        if(token==null || choice==null)return;
        body.BeginChange();
        try {
            new TextRange(body.CaretPosition.Paragraph.ContentStart,body.CaretPosition).Text="";
            var action=(Action)choice.Tag;
            if(action!=PickPhotos && action!=InsertLink)action();
        } finally {body.EndChange();}
        var dialog=(Action)choice.Tag;
        if(dialog==PickPhotos || dialog==InsertLink)dialog();
    }
    bool HandleEditorKey(KeyEventArgs e) {
        var mods=Keyboard.Modifiers;
        if(cardLink!=null) {
            CloseLink();
            if(e.Key==Key.Escape)return e.Handled=true;
        }
        if(previewOwner!=null) {
            if(e.Key==Key.Escape || e.Key==Key.Space)ClosePhoto();
            else if(e.Key==Key.C && mods==ModifierKeys.Control)CopyBitmap((System.Windows.Media.Imaging.BitmapSource)Part<Image>("fullPhoto").Source);
            else if(e.Key==Key.Tab || e.Key==Key.Enter)return true;
            else if(e.Key==Key.Left || e.Key==Key.Right || e.Key==Key.Down || e.Key==Key.Up)return true;
            return e.Handled=true;
        }
        if(palette.IsVisible) {
            if(e.Key==Key.Escape){CloseCommands();return e.Handled=true;}
            if(e.Key==Key.Up || e.Key==Key.Down) {
                int count=commands.Items.Count;
                commands.SelectedIndex=(commands.SelectedIndex+(e.Key==Key.Up?-1:1)+count)%count;
                commands.ScrollIntoView(commands.SelectedItem);
                return e.Handled=true;
            }
            if(e.Key==Key.Enter || e.Key==Key.Tab) {
                CommitChoice(commands.SelectedItem as ListBoxItem);
                return e.Handled=true;
            }
            if(e.Key==Key.Back)ScheduleChoices();
            else if(mods.HasFlag(ModifierKeys.Control) || e.Key==Key.Left || e.Key==Key.Right ||
                e.Key==Key.Home || e.Key==Key.End || e.Key==Key.Delete)CloseCommands();
        }
        if(Part<Border>("historyLayer").IsVisible)return false;
        if(mods==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key==Key.A && !search.IsKeyboardFocused) {
            PickPhotos();return e.Handled=true;
        }
        if(!body.IsKeyboardFocused || body.IsReadOnly)return false;
        if(mods==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key==Key.V)return e.Handled=PasteClipboard(true);
        if(mods==ModifierKeys.None && (e.Key==Key.Space || e.Key==Key.Enter || e.Key==Key.Delete || e.Key==Key.Back)) {
            var photo=SelectedPhoto(body);
            if(photo!=null) {
                if(e.Key==Key.Delete || e.Key==Key.Back)body.Selection.Text="";
                else OpenPhoto(photo,body);
                return e.Handled=true;
            }
        }
        return false;
    }
}
