using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;

partial class CornerNote {
    ListCollectionView view;
    TextBox search;
    bool trash;

    static string PlainText(FlowDocument document) {
        string text = new TextRange(document.ContentStart,document.ContentEnd).Text;
        return text.EndsWith("\r\n",StringComparison.Ordinal) ? text.Substring(0,text.Length-2) : text;
    }
    string BodyText { get { return PlainText(body.Document); } }
    void LoadBody(string content) {
        var doc = new FlowDocument();
        doc.PagePadding = new Thickness(0);
        var style = new Style(typeof(Paragraph));
        style.Setters.Add(new Setter(Paragraph.MarginProperty,new Thickness(0)));
        doc.Resources[typeof(Paragraph)] = style;
        var range = new TextRange(doc.ContentStart,doc.ContentEnd);
        bool restored = false;
        if (File.Exists(path+".rtf")) {
            try {
                using (var stream = File.OpenRead(path+".rtf")) range.Load(stream,DataFormats.Rtf);
                restored = PlainText(doc) == content;
            } catch (ArgumentException) { } catch (IOException) { } catch (FormatException) { }
        }
        if (!restored) {
            doc.Blocks.Clear();
            using (var reader = new StringReader(content)) {
                string line;
                while ((line = reader.ReadLine()) != null) doc.Blocks.Add(new Paragraph(new Run(line)));
            }
            if (doc.Blocks.Count == 0 || content.EndsWith("\n")) doc.Blocks.Add(new Paragraph());
        }
        ExpandPhotos(doc,body);
        body.Document = doc;
    }
    void StoreFormatting(FlowDocument stored) {
        string dest = path+".rtf", temp = dest+".tmp";
        using (var stream = File.Create(temp))
            new TextRange(stored.ContentStart,stored.ContentEnd).Save(stream,DataFormats.Rtf);
        if (File.Exists(dest)) File.Replace(temp,dest,null);
        else File.Move(temp,dest);
    }
    static MenuItem ActionItem(ContextMenu menu,string label,Action action) {
        var parts=label.Split(new[]{"     "},2,StringSplitOptions.None);
        var item = new MenuItem { Header = parts[0],InputGestureText=parts.Length==2?parts[1]:"" };
        item.Click += delegate { action(); };
        menu.Items.Add(item);
        return item;
    }
    void SetupFormatting() {
        var format = new ContextMenu();
        ActionItem(format,"Bold     Ctrl+B",delegate { EditingCommands.ToggleBold.Execute(null,body); });
        ActionItem(format,"Italic     Ctrl+I",delegate { EditingCommands.ToggleItalic.Execute(null,body); });
        ActionItem(format,"Underline     Ctrl+U",delegate { EditingCommands.ToggleUnderline.Execute(null,body); });
        ActionItem(format,"Bulleted list",delegate { EditingCommands.ToggleBullets.Execute(null,body); });
        ActionItem(format,"Numbered list",delegate { EditingCommands.ToggleNumbering.Execute(null,body); });
        format.Items.Add(new Separator());
        foreach (int size in new int[] {13,15,18,22}) {
            ActionItem(format,size+" px",delegate {
                body.Selection.ApplyPropertyValue(TextElement.FontSizeProperty,(double)size);
                body.Focus();
            });
        }
        ConfigureWriting(format);
        var button = Part<Button>("typeSize");
        button.ToolTip = "Text formatting";
        button.Click += delegate { if (!body.IsReadOnly) ShowMenu(format,button); };
        Part<Button>("check").Click += delegate {
            if (body.IsReadOnly) return;
            var paragraph = body.CaretPosition.Paragraph;
            if (paragraph == null) return;
            ToggleTask(paragraph);
            body.Focus();
        };
    }
    // Sidebar labels are derived on load and autosave. Never write a guessed
    // label into the title field, the note file or a version snapshot.
    static void DescribeSidebar(NoteRow row,string title) {
        string heading=(title??"").Trim(),detail="";
        int images=0;
        bool task=false;
        using(var reader=new StringReader(row.Content)) {
            string line;
            while((line=reader.ReadLine())!=null) {
                if(line.Contains("![[cn-")) {
                    line=PhotoRef.Replace(line,delegate(System.Text.RegularExpressions.Match match){
                        images++;
                        return " ";
                    });
                }
                line=line.Trim();
                if(line.Length==0)continue;
                if(line[0]=='☐' || line[0]=='☑') {
                    task=true;
                    line=line.Substring(1).TrimStart();
                } else if(line.StartsWith("– ") || line.StartsWith("• "))line=line.Substring(2).TrimStart();
                if(line.Length==0)continue;
                if(heading.Length==0)heading=line;
                else if(!string.Equals(line,heading,StringComparison.CurrentCultureIgnoreCase)) {
                    detail=line;
                    break;
                }
            }
        }
        string attachments=images==0?"":images==1?"Image":images+" images";
        if(heading.Length==0)heading=images>0?attachments:task?"Checklist":"New Note";
        else if(detail.Length==0 && heading!=attachments)detail=attachments;
        row.Title=heading;
        row.Preview=row.Modified.ToShortTimeString()+(detail.Length==0?"":"   "+detail);
    }
    NoteRow editingOutsideSearch;
    void KeepInSearch(NoteRow note) {
        if (editingOutsideSearch == note) return;
        if (editingOutsideSearch != null) {
            editingOutsideSearch.OutsideSearch = false;
            editingOutsideSearch.NotifyPreviewChanged();
        }
        editingOutsideSearch = note;
        if (note != null) note.OutsideSearch = true;
    }
    bool MatchesQuery(NoteRow row) {
        string query = search.Text.Trim();
        return query.Length == 0 || row.Title.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0 ||
            PhotoRef.Replace(row.Content,"Image").IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0;
    }
    bool Matches(object item) {
        var row = (NoteRow)item;
        return row.Deleted == trash && (row == editingOutsideSearch || MatchesQuery(row));
    }
    void SelectResult() {
        var next = notes.SelectedItem as NoteRow;
        if (next == null && !view.IsEmpty) { notes.SelectedIndex = 0; next = notes.SelectedItem as NoteRow; }
        if (next != null) { if (next != current) LoadNote(next); }
        else {
            loading = true;
            try {
                current = null; dirty = false; save.Stop(); LoadTitle(""); body.Document = new FlowDocument();
                title.IsReadOnly = body.IsReadOnly = true; stamp.Text = ""; UpdateHints();
                Part<TextBlock>("titleHint").Visibility = Part<TextBlock>("bodyHint").Visibility = Visibility.Hidden;
            } finally { loading = false; }
        }
        var status = Part<TextBlock>("listStatus");
        status.Text = view.IsEmpty ? (search.Text.Length>0 ? "No matching notes" : trash ? "No deleted notes" : "No notes") :
            trash ? "Recently Deleted" : "";
        status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
    void RefreshResults() {
        Part<TextBlock>("searchHint").Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        loading = true;
        try { view.Refresh(); notes.SelectedItem = current != null && view.Contains(current) ? current : null; }
        finally { loading = false; }
        SelectResult();
    }
    void Mark(bool deletion) {
        if (current == null || !Flush()) return;
        if (!File.Exists(path)) { dirty = true; if (!Flush()) return; }
        bool previous = deletion ? current.Deleted : current.Pinned;
        string marker = path+(deletion ? ".deleted" : ".pinned");
        try {
            if (previous) File.Delete(marker);
            else using (File.Create(marker)) { }
        } catch (IOException) { stamp.Text = "Could not update note"; return; }
          catch (UnauthorizedAccessException) { stamp.Text = "Note is read-only"; return; }
        if (deletion) {
            KeepInSearch(null);
            current.Deleted = !previous;
        } else current.Pinned = !previous;
        RefreshResults();
    }
    void SetupNoteMenu(ContextMenu menu) {
        ActionItem(menu,"New note     Ctrl+N",NewNote);
        ActionItem(menu,"Search notes     Ctrl+F",delegate { Sidebar(true); search.Focus(); search.SelectAll(); });
        var pin = ActionItem(menu,"Pin note",delegate { Mark(false); });
        var remove = ActionItem(menu,"Delete note",delegate { Mark(true); });
        var collection = ActionItem(menu,"Recently Deleted",delegate {
            if (!Flush()) return;
            trash = !trash; search.Clear(); Sidebar(true); RefreshResults();
        });
        menu.Opened += delegate {
            pin.IsEnabled = current != null && !trash;
            pin.Header = current != null && current.Pinned ? "Unpin note" : "Pin note";
            remove.IsEnabled = current != null;
            remove.Header = trash ? "Restore note" : "Move to Recently Deleted";
            collection.Header = trash ? "Show all notes" : "Recently Deleted";
        };
        menu.Items.Add(new Separator());
    }
}
