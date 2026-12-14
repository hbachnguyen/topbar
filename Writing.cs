using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

partial class CornerNote {
    static string ParagraphText(Paragraph p) { return new TextRange(p.ContentStart,p.ContentEnd).Text; }
    // Each checkbox occupies a single editable position. Save its checked
    // state as a plain prefix so old notes and text-only copies stay readable.
    static bool IsTask(ContentControl host) {
        return host!=null && (Equals(host.Tag,"☐ ") || Equals(host.Tag,"☑ "));
    }
    static InlineUIContainer FirstTask(Paragraph p) {
        for(var pos=p.ContentStart;pos!=null && pos.CompareTo(p.ContentEnd)<0;
            pos=pos.GetNextContextPosition(LogicalDirection.Forward)) {
            var kind=pos.GetPointerContext(LogicalDirection.Forward);
            if(kind==TextPointerContext.Text)return null;
            var next=pos.GetAdjacentElement(LogicalDirection.Forward);
            if(next is LineBreak)return null;
            if(kind==TextPointerContext.EmbeddedElement)
                return IsTask(next as ContentControl) ? pos.Parent as InlineUIContainer : null;
        }
        return null;
    }
    static string ItemPrefix(Paragraph p) {
        var task=FirstTask(p);
        if(task!=null)return ((string)((ContentControl)task.Child).Tag).Substring(0,1);
        string text=ParagraphText(p);
        foreach(string prefix in new string[]{"– ","☐ ","☑ ","☐","☑"})
            if(text.StartsWith(prefix,StringComparison.Ordinal))return prefix;
        return "";
    }
    void WireTask(ContentControl host,RichTextBox editor) {
        host.Template=(ControlTemplate)window.Resources["taskTemplate"];
        host.ApplyTemplate();
        var box=(CheckBox)host.Template.FindName("taskButton",host);
        box.IsChecked=Equals(host.Tag,"☑ ");
        box.IsEnabled=editor==body && !editor.IsReadOnly;
        var item=(InlineUIContainer)host.Parent;
        string label=ParagraphText(item.ElementStart.Paragraph).Trim();
        System.Windows.Automation.AutomationProperties.SetName(box,label.Length>0?label:"Checklist item");
        box.Click-=ClickTask;
        box.Click+=ClickTask;
    }
    void ClickTask(object sender,RoutedEventArgs e) {
        var box=(CheckBox)sender;
        var host=(ContentControl)box.TemplatedParent;
        var item=host.Parent as InlineUIContainer;
        if(item==null || body.IsReadOnly)return;
        e.Handled=true;
        ChangeTask(item,box.IsChecked==true);
    }
    InlineUIContainer NewTask(bool done) {
        return new InlineUIContainer(new ContentControl {Tag=done?"☑ ":"☐ ",Focusable=false,IsTabStop=false}) {
            BaselineAlignment=BaselineAlignment.Center
        };
    }
    void ChangeTask(InlineUIContainer old,bool done) {
        // Replace one inline inside an undo unit. Avoid moving the selection
        // to the clicked line, or scrolling a distant caret into view.
        body.BeginChange();
        try {
            var next=NewTask(done);
            old.SiblingInlines.InsertBefore(old,next);
            old.SiblingInlines.Remove(old);
            WireTask((ContentControl)next.Child,body);
            SoftReveal(next.Child,.78);
        } finally {body.EndChange();}
    }
    static void TaskIndent(Paragraph p) {
        p.Margin=new Thickness(Math.Max(26,p.Margin.Left),0,0,0);
        p.TextIndent=-26;
    }
    void SetItem(Paragraph p,string marker) {
        body.BeginChange();
        try {
            var task=FirstTask(p);
            if(task!=null)task.SiblingInlines.Remove(task);
            else {
                var prefix=ItemPrefix(p);
                if(prefix.Length>0)new TextRange(p.ContentStart,AtOffset(p,prefix.Length)).Text="";
            }
            if(marker.StartsWith("☐") || marker.StartsWith("☑")) {
                var item=NewTask(marker.StartsWith("☑"));
                if(p.Inlines.FirstInline==null)p.Inlines.Add(item);
                else p.Inlines.InsertBefore(p.Inlines.FirstInline,item);
                TaskIndent(p);
                WireTask((ContentControl)item.Child,body);
                body.CaretPosition=item.ElementEnd;
            } else {
                p.Margin=marker.Length==0?new Thickness(0):new Thickness(Math.Max(24,p.Margin.Left),0,0,0);
                p.TextIndent=marker.Length==0?0:-15;
                var range=new TextRange(p.ContentStart,p.ContentStart);
                range.Text=marker;
                body.CaretPosition=range.End;
            }
        } finally {body.EndChange();}
    }
    void ToggleTask(Paragraph p) {
        var task=FirstTask(p);
        if(task!=null)ChangeTask(task,!Equals(((ContentControl)task.Child).Tag,"☑ "));
        else {
            int offset=new TextRange(p.ContentStart,body.CaretPosition).Text.Length;
            int previous=ItemPrefix(p).Length;
            SetItem(p,"☐ ");
            if(offset>previous)body.CaretPosition=AtOffset(p,offset-previous+1);
        }
    }
    static readonly System.Text.RegularExpressions.Regex TaskMarkers=
        new System.Text.RegularExpressions.Regex(@"(?m)^[ \t]*(?<box>[☐☑] ?)");
    void ExpandTasks(FlowDocument doc,RichTextBox editor) {
        foreach(var p in System.Linq.Enumerable.ToArray(Paragraphs(doc))) {
            string text=ParagraphText(p);
            var matches=TaskMarkers.Matches(text);
            for(int i=matches.Count-1;i>=0;i--) {
                var box=matches[i].Groups["box"];
                var span=new TextRange(AtOffset(p,box.Index),AtOffset(p,box.Index+box.Length));
                if(span.Text!=box.Value)continue;
                span.Text="";
                InlineUIContainer item;
                if(box.Index==0) {
                    item=NewTask(box.Value.StartsWith("☑"));
                    if(p.Inlines.FirstInline==null)p.Inlines.Add(item);
                    else p.Inlines.InsertBefore(p.Inlines.FirstInline,item);
                    TaskIndent(p);
                } else {
                    var pos=span.Start;
                    item=new InlineUIContainer(new ContentControl {Tag=box.Value.Substring(0,1)+" ",Focusable=false,IsTabStop=false},pos);
                    item.BaselineAlignment=BaselineAlignment.Center;
                }
                WireTask((ContentControl)item.Child,editor);
            }
        }
    }
    void ConvertTypedMarker(Paragraph p,string marker) {
        new TextRange(p.ContentStart,body.CaretPosition).Text = "";
        if (marker == "-" || marker == "[]" || marker == "[ ]" || marker == "[x]") {
            SetItem(p,marker == "-" ? "– " : marker == "[x]" ? "☑ " : "☐ ");
        } else {
            bool numbered = marker.EndsWith(".");
            (numbered ? EditingCommands.ToggleNumbering : EditingCommands.ToggleBullets).Execute(null,body);
            var item = p.Parent as ListItem;
            if (numbered && item != null) ((List)item.Parent).StartIndex = int.Parse(marker.TrimEnd('.'));
        }
    }
    void StyleParagraph(double size,FontWeight weight,string family,bool quote) {
        var selection = body.Selection;
        Paragraph first = selection.Start.Paragraph, last = selection.End.Paragraph;
        if (first == null) return;
        body.BeginChange();
        try {
            for (Paragraph p = first; p != null; p = p.NextBlock as Paragraph) {
                var range = new TextRange(p.ContentStart,p.ContentEnd);
                p.FontSize = size; p.FontWeight = weight; p.FontFamily = new FontFamily(family);
                range.ApplyPropertyValue(TextElement.FontSizeProperty,size);
                range.ApplyPropertyValue(TextElement.FontWeightProperty,weight);
                range.ApplyPropertyValue(TextElement.FontFamilyProperty,p.FontFamily);
                if (quote) { p.Margin = new Thickness(18,2,0,2); p.FontStyle = FontStyles.Italic; }
                else { p.Margin = new Thickness(0); p.FontStyle = FontStyles.Normal; }
                if (p == last || last == null) break;
            }
        } finally { body.EndChange(); }
        body.Focus();
    }
    void ConfigureWriting(ContextMenu format) {
        SpellCheck.SetIsEnabled(body,true);
        var styles = new MenuItem { Header = "Paragraph style" };
        format.Items.Insert(0,styles);
        string[] names = {"Title","Heading","Subheading","Body","Monospaced","Block quote"};
        double[] sizes = {26,21,17,15,14,15};
        for (int i=0;i<names.Length;i++) {
            int index = i;
            var item = new MenuItem {Header=names[i]};
            item.Click += delegate { StyleParagraph(sizes[index],index<3 ? FontWeights.Bold : FontWeights.Normal,
                index==4 ? "Consolas" : "Segoe UI",index==5); };
            styles.Items.Add(item);
        }
        ActionItem(format,"Strikethrough",delegate {
            var selection = body.Selection;
            var decoration = selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            var result = decoration == null ? new TextDecorationCollection() : decoration.Clone();
            bool removed = false;
            for (int i=result.Count-1;i>=0;i--) if(result[i].Location==TextDecorationLocation.Strikethrough) {result.RemoveAt(i); removed=true;}
            if (!removed) result.Add(TextDecorations.Strikethrough[0]);
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty,result); body.Focus();
        });
        ActionItem(format,"Highlight",delegate {
            var brush = body.Selection.GetPropertyValue(TextElement.BackgroundProperty) as SolidColorBrush;
            var highlight = lightTheme == true ? Brushes.Khaki : Brushes.DarkGoldenrod;
            body.Selection.ApplyPropertyValue(TextElement.BackgroundProperty,
                brush != null && (brush.Color == Brushes.Khaki.Color || brush.Color == Brushes.DarkGoldenrod.Color) ? Brushes.Transparent : highlight);
            body.Focus();
        });
        ActionItem(format,"Dashed list",delegate { var p=body.CaretPosition.Paragraph; if(p!=null) SetItem(p,"– "); body.Focus(); });
        var align = new MenuItem {Header="Alignment"}; format.Items.Add(align);
        foreach (var cmd in new RoutedUICommand[]{EditingCommands.AlignLeft,EditingCommands.AlignCenter,EditingCommands.AlignRight,EditingCommands.AlignJustify})
            align.Items.Add(new MenuItem {Header=cmd.Text,Command=cmd,CommandTarget=body});
        ActionItem(format,"Insert link     Ctrl+K",InsertLink);
        ActionItem(format,"Clear character formatting",delegate { body.Selection.ClearAllProperties(); body.Focus(); });
        body.AddHandler(Hyperlink.RequestNavigateEvent,new System.Windows.Navigation.RequestNavigateEventHandler(delegate(object s,System.Windows.Navigation.RequestNavigateEventArgs e) {
            LaunchLink(e.Uri);
            e.Handled=true;
        }));
        body.PreviewKeyDown += WritingKey;
    }
    static bool AllowedLink(Uri uri) {
        return uri!=null && uri.IsAbsoluteUri && (uri.Scheme=="https" || uri.Scheme=="http" || uri.Scheme=="mailto");
    }
    static readonly System.Text.RegularExpressions.Regex InlineMarkup =
        new System.Text.RegularExpressions.Regex(@"(?<![\w\\])(?<mark>\*\*|__|~~|==|`|\*|_)(?<label>\S(?:[^\r\n]*?\S)?)\k<mark>$");

    bool FinishInline(Paragraph p,bool space) {
        string before=new TextRange(p.ContentStart,body.CaretPosition).Text;
        if(before.Length<3 || "*_~=`".IndexOf(before[before.Length-1])<0)return false;
        var match=InlineMarkup.Match(before);
        if(!match.Success)return false;
        string label=match.Groups["label"].Value, mark=match.Groups["mark"].Value;
        body.BeginChange();
        try {
            var start=AtOffset(p,match.Index);
            new TextRange(start,body.CaretPosition).Text=label+(space?" ":"");
            var range=new TextRange(AtOffset(p,match.Index),AtOffset(p,match.Index+label.Length));
            if(mark=="**" || mark=="__")range.ApplyPropertyValue(TextElement.FontWeightProperty,FontWeights.Bold);
            else if(mark=="*" || mark=="_")range.ApplyPropertyValue(TextElement.FontStyleProperty,FontStyles.Italic);
            else if(mark=="~~")range.ApplyPropertyValue(Inline.TextDecorationsProperty,TextDecorations.Strikethrough);
            else if(mark=="==")range.ApplyPropertyValue(TextElement.BackgroundProperty,lightTheme==true?Brushes.Khaki:Brushes.DarkGoldenrod);
            else range.ApplyPropertyValue(TextElement.FontFamilyProperty,new FontFamily("Consolas"));
            body.CaretPosition=AtOffset(p,match.Index+label.Length+(space?1:0));
        } finally { body.EndChange(); }
        return true;
    }
    void InsertLink() {
        var url = new TextBox {Text=body.Selection.Text,Margin=new Thickness(0,6,0,12),Padding=new Thickness(4)};
        var insert = new Button {Content="Insert link",IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right,Padding=new Thickness(12,3,12,3)};
        var panel = new StackPanel {Margin=new Thickness(16)};
        panel.Children.Add(new TextBlock {Text="Link address"}); panel.Children.Add(url); panel.Children.Add(insert);
        var dialog = new Window {Title="Insert link",Owner=window,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ShowInTaskbar=false,Width=350,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,Content=panel};
        dialog.SetResourceReference(Window.BackgroundProperty,"Chrome");
        dialog.SetResourceReference(Window.ForegroundProperty,"Ink");
        url.SetResourceReference(Control.BackgroundProperty,"Paper");
        insert.SetResourceReference(Control.BackgroundProperty,"Hover");
        InstallEditMenu(url);
        Uri address=null;
        insert.Click += delegate {
            if (Uri.TryCreate(url.Text.Trim(),UriKind.Absolute,out address) && AllowedLink(address)) dialog.DialogResult=true;
            else {url.ToolTip="Enter an https, http, or mailto address";url.SelectAll();url.Focus();}
        };
        dialog.ContentRendered += delegate { url.Focus(); url.SelectAll(); };
        dialog.PreviewKeyDown += delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape)dialog.DialogResult=false;};
        if(dialog.ShowDialog()!=true) return;
        body.Focus();
        ApplyLink(address);
    }
    void ApplyLink(Uri address) {
        // A hyperlink is inline and cannot span paragraph boundaries.
        if(body.Selection.Start.Paragraph!=body.Selection.End.Paragraph) {stamp.Text="Select text within one paragraph";return;}
        var existing = body.Selection.Start.Parent as FrameworkContentElement;
        while(existing!=null && !(existing is Paragraph)) {
            var link = existing as Hyperlink;
            if(link!=null){link.NavigateUri=address;PaintLink(link);return;}
            existing=existing.Parent as FrameworkContentElement;
        }
        if(body.Selection.IsEmpty) body.Selection.Text=address.AbsoluteUri;
        var text=body.Selection.Text;
        // Reinsert the label as a single inline to support selection across styled runs.
        var pos=body.Selection.Start;
        body.Selection.Text="";
        var h=new Hyperlink(new Run(text),pos){NavigateUri=address};
        PaintLink(h);
        body.CaretPosition=h.ElementEnd;
    }
    void Heading(int level) {
        StyleParagraph(new double[]{15,26,21,17}[level],level==0?FontWeights.Normal:FontWeights.Bold,"Segoe UI",false);
    }
    void WritingKey(object sender,KeyEventArgs e) {
        if (body.IsReadOnly) return;
        var p = body.CaretPosition.Paragraph;
        if (p == null) return;
        var mods = Keyboard.Modifiers;
        if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key>=Key.D0 && e.Key<=Key.D3) {
            Heading(e.Key-Key.D0); e.Handled=true; return;
        }
        if(e.Key!=Key.Enter && e.Key!=Key.Space && e.Key!=Key.Back && e.Key!=Key.Tab &&
           e.Key!=Key.K && e.Key!=Key.OemOpenBrackets && e.Key!=Key.OemCloseBrackets)return;
        string prefix = ItemPrefix(p);
        if(e.Key==Key.Enter && mods==ModifierKeys.Control) {
            ToggleTask(p);
            e.Handled=true;return;
        }
        if ((e.Key==Key.Space || e.Key==Key.Enter) && mods==ModifierKeys.None && body.Selection.IsEmpty &&
            FinishInline(p,e.Key==Key.Space) && e.Key==Key.Space) {e.Handled=true;return;}
        if(e.Key==Key.K && mods==ModifierKeys.Control) InsertLink();
        else if(e.Key==Key.Enter && mods==ModifierKeys.None && p.Parent is ListItem && ParagraphText(p).Length==0)
            EditingCommands.DecreaseIndentation.Execute(null,body);
        else if (e.Key == Key.Space && mods == ModifierKeys.None && body.Selection.IsEmpty && !(p.Parent is ListItem)) {
            string token = new TextRange(p.ContentStart,body.CaretPosition).Text;
            if (token=="– [ ]" || token=="– [x]" || token=="– [X]" || token=="- [ ]" || token=="- [x]") {
                body.BeginChange();
                try { new TextRange(p.ContentStart,body.CaretPosition).Text=""; SetItem(p,token.EndsWith("[ ]")?"☐ ":"☑ "); }
                finally { body.EndChange(); }
                e.Handled=true; return;
            }
            if (token==">" || System.Text.RegularExpressions.Regex.IsMatch(token,"^#{1,6}$")) {
                new TextRange(p.ContentStart,body.CaretPosition).Text="";
                bool quote=token==">";
                StyleParagraph(quote?15:new double[]{26,23,20,18,16,15}[token.Length-1],quote?FontWeights.Normal:FontWeights.Bold,"Segoe UI",quote);
                e.Handled=true;return;
            }
            if (token != "-" && token != "*" && token != "[]" && token != "[ ]" && token != "[x]" &&
                !System.Text.RegularExpressions.Regex.IsMatch(token,@"^[1-9][0-9]{0,5}\.$")) return;
            body.BeginChange();
            try { ConvertTypedMarker(p,token); } finally { body.EndChange(); }
        } else if (e.Key == Key.Enter && mods == ModifierKeys.None && prefix.Length != 0) {
            body.BeginChange();
            try {
                if (FirstTask(p)!=null ? ParagraphText(p).Length==1 : ParagraphText(p).TrimEnd()==prefix.TrimEnd()) SetItem(p,"");
                else {
                    EditingCommands.EnterParagraphBreak.Execute(null,body);
                    var next = body.CaretPosition.Paragraph;
                    if(next!=null) SetItem(next,prefix=="– " ? prefix : "☐ ");
                }
            } finally { body.EndChange(); }
        } else if(e.Key==Key.Enter && mods==ModifierKeys.None && body.Selection.IsEmpty &&
                  !(p.Parent is ListItem) && p.FontSize>15 && p.FontWeight==FontWeights.Bold &&
                  new TextRange(body.CaretPosition,p.ContentEnd).Text.Length==0) {
            body.BeginChange();
            try {EditingCommands.EnterParagraphBreak.Execute(null,body); Heading(0);}
            finally {body.EndChange();}
        } else if ((e.Key==Key.Tab && (mods==ModifierKeys.None || mods==ModifierKeys.Shift) ||
                   (e.Key==Key.OemOpenBrackets || e.Key==Key.OemCloseBrackets) && mods==ModifierKeys.Control)) {
            bool outward = mods==ModifierKeys.Shift || e.Key==Key.OemOpenBrackets;
            if (p.Parent is ListItem) (outward ? EditingCommands.DecreaseIndentation : EditingCommands.IncreaseIndentation).Execute(null,body);
            else {
                double indent = Math.Max(0,Math.Min(360,p.Margin.Left+(outward ? -24 : 24)));
                if ((indent==0 || (outward && indent<26 && FirstTask(p)!=null)) && prefix.Length!=0) SetItem(p,"");
                else p.Margin = new Thickness(indent,p.Margin.Top,p.Margin.Right,p.Margin.Bottom);
            }
        } else if(e.Key==Key.Back && body.Selection.IsEmpty && prefix.Length!=0 &&
                  new TextRange(p.ContentStart,body.CaretPosition).Text==(FirstTask(p)==null?prefix:" ")) SetItem(p,"");
        else return;
        e.Handled=true;
    }
}
