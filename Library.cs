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
    public string Preview { get; set; }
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
        search.TextChanged += delegate { if (Flush()) RefreshResults(); };
        notes.SelectionChanged += delegate {
            var next = notes.SelectedItem as NoteRow;
            if (loading || next == null || next == current) return;
            if (Flush()) LoadNote(next);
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
            if (!string.IsNullOrWhiteSpace(name)) row.Title = name;
            row.Modified = File.GetLastWriteTime(file);
            row.Content = reader.ReadToEnd();
            row.Pinned = File.Exists(file+".pinned"); row.Deleted = File.Exists(file+".deleted");
            row.Preview = Preview(row);
        }
        return row;
    }
    void LoadNote(NoteRow row) {
        string name = "", content = "";
        if (File.Exists(row.FilePath)) {
            using (var reader = File.OpenText(row.FilePath)) { name = reader.ReadLine() ?? ""; content = reader.ReadToEnd(); }
        }
        loading = true;
        try {
            BeginVisit(); save.Stop(); current = row; path = row.FilePath;
            title.Text = name; LoadBody(content); title.IsReadOnly = body.IsReadOnly = row.Deleted; dirty = false; saveBlocked = false;
            SetStamp(row.Modified); UpdateHints();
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
        current.Title = string.IsNullOrWhiteSpace(title.Text) ? "New Note" : title.Text;
        current.Content = content; current.Preview = Preview(current);
        current.NotifyPreviewChanged();
        if(view.Count>0 && view.GetItemAt(0)==current && current.Modified>=oldTime && current.Section==oldSection && Matches(current)) return;
        loading = true;
        var selected = notes.SelectedItem;
        try { ((ListCollectionView)notes.ItemsSource).Refresh(); notes.SelectedItem = selected; } finally { loading = false; }
        if (notes.SelectedItem == null) SelectResult();
    }
    void Sidebar(bool visible) {
        var side = Part<Border>("sidebar");
        double from = side.Width;
        double to = visible ? 252 : 0;
        side.BeginAnimation(FrameworkElement.WidthProperty,null);
        side.Width = to;
        if (SystemParameters.ClientAreaAnimation && Math.Abs(from-to) > 0.1) {
            var slide = new System.Windows.Media.Animation.DoubleAnimation(from,to,TimeSpan.FromMilliseconds(160));
            slide.EasingFunction = new System.Windows.Media.Animation.CubicEase {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            slide.FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop;
            side.BeginAnimation(FrameworkElement.WidthProperty,slide);
        }
        Part<Button>("expandSide").Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
    }
}
