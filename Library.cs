using System.Windows.Media;
using System.Windows.Media.Animation;
using System;
using System.Diagnostics;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

public class NoteRow : INotifyPropertyChanged {
    public event PropertyChangedEventHandler PropertyChanged;
    public void NotifyPreviewChanged() {
        var notify=PropertyChanged;
        if (notify!=null) {
            notify(this,new PropertyChangedEventArgs("Title"));
            notify(this,new PropertyChangedEventArgs("Preview"));
        }
    }
    public string FilePath { get; set; }
    public string Title { get; set; }
    string preview;
    internal bool OutsideSearch;
    public string Preview {
        get { return OutsideSearch ? "Editing  ·  Outside search" : preview; }
        set { preview = value; }
    }
    public DateTime Modified { get; set; }
    public bool Pinned { get; set; }
    public bool PinAtTop { get { return Pinned && !Deleted; } }
    public bool Deleted { get; set; }
    public string Content { get; set; }
    public string Section { get { return Pinned && !Deleted ? "Pinned" : Modified.ToLongDateString(); } }
}

partial class CornerNote {
    [DllImport("user32",EntryPoint="GetWindowThreadProcessId")]
    static extern uint WindowProcess(IntPtr window,out uint process);
    readonly uint processId = (uint)Process.GetCurrentProcess().Id;
    bool loading, expanded, saveBlocked;
    string library;
    ListBox notes;
    readonly ObservableCollection<NoteRow> rows = new ObservableCollection<NoteRow>();
    NoteRow current;

    void InitializeLibrary(string file) {
        library = Path.Combine(Path.GetDirectoryName(file),"CornerNote Library");
        notes = Part<ListBox>("notes");
        if (Directory.Exists(library)) {
            foreach (string entry in Directory.GetFiles(library,"*.txt",SearchOption.AllDirectories))
                rows.Add(Describe(entry));
        }
        if (File.Exists(file) || rows.Count == 0) rows.Add(Describe(file));
        view = new ListCollectionView(rows);
        search = Part<TextBox>("search");
        view.Filter = Matches;
        view.SortDescriptions.Add(new SortDescription("PinAtTop",ListSortDirection.Descending));
        view.SortDescriptions.Add(new SortDescription("Modified",ListSortDirection.Descending));
        view.GroupDescriptions.Add(new PropertyGroupDescription("Section"));
        notes.ItemsSource = view;
        notes.SelectedIndex = 0;
        SelectResult();
        search.TextChanged += delegate {
            if (!Flush()) return;
            KeepInSearch(null);
            RefreshResults();
        };
        notes.SelectionChanged += delegate {
            var next = notes.SelectedItem as NoteRow;
            if (loading || next == null || next == current) return;
            if (Flush()) {
                LoadNote(next);
                if (editingOutsideSearch != null) {
                    KeepInSearch(null);
                    RefreshResults();
                }
            }
            else { loading = true; notes.SelectedItem = current; loading = false; }
        };
        Part<Button>("compose").Click += delegate { NewNote(); };
        Part<Button>("collapseSide").Click += delegate { Sidebar(false); };
        Part<Button>("expandSide").Click += delegate { Sidebar(true); };
    }
    static NoteRow Describe(string file) {
        var row = new NoteRow { FilePath = file, Modified = DateTime.Now, Title = "New Note", Preview = "", Content = "" };
        if (!File.Exists(file)) return row;
        using (var reader = File.OpenText(file)) {
            string name = reader.ReadLine();
            row.Modified = File.GetLastWriteTime(file);
            row.Content = reader.ReadToEnd();
            row.Pinned = File.Exists(file+".pinned"); row.Deleted = File.Exists(file+".deleted");
            DescribeSidebar(row,name);
        }
        return row;
    }
    // The title TextBox is reused across notes, unlike the body document.
    // Replace its value without keeping the previous note in Undo or Redo.
    void LoadTitle(string value) {
        bool undoEnabled = title.IsUndoEnabled;
        title.IsUndoEnabled = false;
        try { title.Text = value; }
        finally { title.IsUndoEnabled = undoEnabled; }
    }
    void LoadNote(NoteRow row) {
        string name = "", content = "";
        if (File.Exists(row.FilePath)) {
            using (var reader = File.OpenText(row.FilePath)) { name = reader.ReadLine() ?? ""; content = reader.ReadToEnd(); }
        }
        loading = true;
        try {
            BeginVisit(); save.Stop(); current = row; path = row.FilePath;
            LoadTitle(name); title.IsReadOnly = body.IsReadOnly = row.Deleted; LoadBody(content); dirty = false; saveBlocked = false;
            SetStamp(row.Modified); UpdateHints();
            if(body.IsVisible)SoftReveal(body,.94);
        } finally { loading = false; }
    }
    void NewNote() {
        if (!Flush()) return;
        trash = false; search.Clear(); RefreshResults();
        if (current != null && title.Text.Length == 0 && BodyText.Length == 0) { title.Focus(); return; }
        var row = Describe(Path.Combine(library,Guid.NewGuid().ToString("N")+".txt"));
        rows.Add(row); notes.SelectedItem = row; notes.ScrollIntoView(row); title.Focus();
    }
    void UpdateCurrentRow(string content) {
        string oldSection=current.Section; DateTime oldTime=current.Modified;
        current.Modified = DateTime.Now;
        current.Content = content;
        DescribeSidebar(current,title.Text);
        // Autosave must not evict the note that still owns the caret.
        KeepInSearch(!trash && !MatchesQuery(current) ? current : null);
        current.NotifyPreviewChanged();
        if(view.Count>0 && view.GetItemAt(0)==current && current.Modified>=oldTime && current.Section==oldSection && Matches(current)) return;
        loading = true;
        var selected = notes.SelectedItem;
        try { ((ListCollectionView)notes.ItemsSource).Refresh(); notes.SelectedItem = selected; } finally { loading = false; }
        if (notes.SelectedItem == null) SelectResult();
    }
    readonly TranslateTransform slidePanel = new TranslateTransform();
    readonly TranslateTransform slidePage = new TranslateTransform();
    readonly TranslateTransform centerTools = new TranslateTransform();
    readonly TranslateTransform centerStamp = new TranslateTransform();
    bool sidebarShown = true;
    int sidebarRun;

    void Sidebar(bool visible) {
        if (visible == sidebarShown) return;
        sidebarShown = visible;
        int run = ++sidebarRun;
        var side = Part<Border>("sidebar");
        var page = Part<Border>("editorPage");
        var toggle = Part<Button>("expandSide");
        double width = side.Width;
        double from = width + slidePanel.X;
        double to = visible ? width : 0;
        side.Visibility = Visibility.Visible;
        side.RenderTransform = slidePanel;
        page.RenderTransform = slidePage;
        Part<StackPanel>("editorTools").RenderTransform = centerTools;
        stamp.RenderTransform = centerStamp;
        // Keep the document full width while sliding. Only reflow once per toggle.
        page.Margin = new Thickness(0);
        toggle.Visibility = Visibility.Visible;
        toggle.IsHitTestVisible = !visible;
        var time = TimeSpan.FromMilliseconds(235 * Math.Sqrt(Math.Abs(to-from)/width));
        Action finish = delegate {
            if (run != sidebarRun) return;
            page.Margin = new Thickness(to,0,0,0);
            foreach (var move in new[]{slidePage,centerTools,centerStamp,slidePanel})
                move.BeginAnimation(TranslateTransform.XProperty,null);
            slidePanel.X = to-width;
            toggle.BeginAnimation(UIElement.OpacityProperty,null);
            toggle.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            side.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        };
        if (!SystemParameters.ClientAreaAnimation || time.TotalMilliseconds < 16) {
            finish(); return;
        }
        Func<double,double,DoubleAnimation> motion = (start,end) =>
            new DoubleAnimation(start,end,time) {
                EasingFunction = new SineEase { EasingMode=EasingMode.EaseInOut }
            };
        slidePage.BeginAnimation(TranslateTransform.XProperty,motion(from,to));
        centerTools.BeginAnimation(TranslateTransform.XProperty,motion(-from/2,-to/2));
        centerStamp.BeginAnimation(TranslateTransform.XProperty,motion(-from/2,-to/2));
        toggle.BeginAnimation(UIElement.OpacityProperty,motion(1-from/width,1-to/width));
        var slide = motion(from-width,to-width);
        slide.Completed += delegate { finish(); };
        slidePanel.BeginAnimation(TranslateTransform.XProperty,slide);
    }
}