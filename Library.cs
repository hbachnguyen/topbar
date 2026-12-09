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

public class NoteRow {
    public string FilePath { get; set; }
    public string Title { get; set; }
    public string Preview { get; set; }
    public DateTime Modified { get; set; }
    public DateTime Day { get { return Modified.Date; } }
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
        var view = new ListCollectionView(rows);
        view.SortDescriptions.Add(new SortDescription("Modified",ListSortDirection.Descending));
        view.GroupDescriptions.Add(new PropertyGroupDescription("Day"));
        notes.ItemsSource = view;
        notes.SelectedIndex = 0;
        LoadNote((NoteRow)notes.SelectedItem);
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
        var row = new NoteRow { FilePath = file, Modified = DateTime.Now, Title = "New Note", Preview = "" };
        if (!File.Exists(file)) return row;
        using (var reader = File.OpenText(file)) {
            string name = reader.ReadLine();
            if (!string.IsNullOrWhiteSpace(name)) row.Title = name;
            row.Modified = File.GetLastWriteTime(file);
            row.Preview = row.Modified.ToShortTimeString() + "   " + (reader.ReadLine() ?? "");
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
            save.Stop(); current = row; path = row.FilePath;
            title.Text = name; body.Text = content; dirty = false; saveBlocked = false;
            SetStamp(row.Modified); UpdateHints();
        } finally { loading = false; }
    }
    void NewNote() {
        if (!Flush()) return;
        if (title.Text.Length == 0 && body.Text.Length == 0) { title.Focus(); return; }
        var row = Describe(Path.Combine(library,Guid.NewGuid().ToString("N")+".txt"));
        rows.Add(row); notes.SelectedItem = row; notes.ScrollIntoView(row); title.Focus();
    }
    void UpdateCurrentRow() {
        current.Modified = DateTime.Now;
        current.Title = string.IsNullOrWhiteSpace(title.Text) ? "New Note" : title.Text;
        using (var reader = new StringReader(body.Text))
            current.Preview = current.Modified.ToShortTimeString() + "   " + (reader.ReadLine() ?? "");
        loading = true;
        var selected = notes.SelectedItem;
        try { ((ListCollectionView)notes.ItemsSource).Refresh(); notes.SelectedItem = selected; } finally { loading = false; }
    }
    void Sidebar(bool visible) {
        Part<ColumnDefinition>("sideColumn").Width = new GridLength(visible ? 286 : 0);
        Part<Border>("sidebar").Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Part<Button>("expandSide").Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
    }
}
