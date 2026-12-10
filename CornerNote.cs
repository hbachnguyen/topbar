using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

partial class CornerNote {
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr order, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd, out RectPixels rect);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32")] static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32")] static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32",EntryPoint="SetWindowLongW")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr pid);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
    struct RectPixels { public int Left, Top, Right, Bottom; }
    readonly DispatcherTimer themeTimer = new DispatcherTimer();
    bool? lightTheme;
    readonly Window window;
    readonly TextBox title;
    readonly RichTextBox body;
    readonly TextBlock stamp;
    readonly DispatcherTimer poll = new DispatcherTimer(), save = new DispatcherTimer();
    readonly Stopwatch dwell = new Stopwatch();
    string path;
    bool latched, dirty, quitting;
    string cornerMonitor;

    [STAThread] static void Main() {
        bool first;
        using (var mutex = new Mutex(true, @"Local\CornerNote.QuickNote", out first)) {
            if (!first) return;
            SetProcessDpiAwarenessContext((IntPtr)(-4));
            var app = new Application();
            try {
                var note = new CornerNote(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Quick Note.txt"));
                app.MainWindow = note.window;
                app.Run();
            } catch (Exception e) { MessageBox.Show(e.Message,"CornerNote",MessageBoxButton.OK,MessageBoxImage.Error); }
        }
    }
    T Part<T>(string name) where T : class { return (T)window.FindName(name); }
    internal CornerNote(string file) {
        path = file;
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CornerNote.xaml"))
            window = (Window)XamlReader.Load(s);
        title = Part<TextBox>("titleBox"); body = Part<RichTextBox>("bodyBox"); stamp = Part<TextBlock>("stamp");
        RefreshTheme();
        window.SourceInitialized += delegate {
            var h = new WindowInteropHelper(window).Handle;
            SetWindowLong(h,-20,(GetWindowLong(h,-20) & ~0x40000) | 0x80);
        };
        themeTimer.Interval = TimeSpan.FromSeconds(1);
        themeTimer.Tick += delegate { if (window.IsVisible) RefreshTheme(); };
        window.IsVisibleChanged += delegate { if(window.IsVisible)themeTimer.Start(); else themeTimer.Stop(); };
        InitializeLibrary(file);
        if(Application.Current!=null) Application.Current.Resources.MergedDictionaries.Add(window.Resources);
        foreach(var input in new System.Windows.Controls.Primitives.TextBoxBase[]{title,body,search}) InstallEditMenu(input);
        body.LayoutUpdated += AlignBodyHint;
        title.TextChanged += Changed; body.TextChanged += Changed;
        save.Interval = TimeSpan.FromMilliseconds(450);
        save.Tick += delegate { save.Stop(); Flush(); };
        poll.Interval = TimeSpan.FromMilliseconds(60);
        poll.Tick += delegate {
            if (window.IsVisible && !window.IsActive && !saveBlocked) {
                IntPtr foreground = GetForegroundWindow();
                uint owner;
                if (foreground != IntPtr.Zero && WindowProcess(foreground,out owner) != 0 && owner != processId) HideNote();
            }
            CheckCorner();
        };
        poll.Start();
        window.Topmost = true;
        StylePin();
        Part<Button>("pin").Click += delegate { window.Topmost = !window.Topmost; StylePin(); };
        Part<Button>("dismiss").Click += delegate { HideNote(); };
        Part<Button>("minimize").Click += delegate { HideNote(); };
        Part<Button>("zoom").Click += delegate {
            var monitor = Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle);
            expanded = !expanded;
            Open(monitor);
        };
        var tray = new Forms.NotifyIcon();
        tray.Text = "CornerNote";
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
        var trayMenu = new Forms.ContextMenuStrip();
        trayMenu.Items.Add("Open CornerNote",null,delegate { Open(Forms.Screen.FromPoint(Forms.Cursor.Position)); });
        trayMenu.Items.Add("Quit CornerNote",null,delegate { if (Flush()) { quitting=true; window.Close(); } });
        trayMenu.ShowImageMargin=false;
        trayMenu.Opening+=delegate {
            RefreshTheme();
            trayMenu.BackColor=DrawingColor("Chrome"); trayMenu.ForeColor=DrawingColor("Ink");
            trayMenu.Renderer=new Forms.ToolStripProfessionalRenderer(new TrayColors(DrawingColor("Hover"),DrawingColor("Edge"))) {RoundedEdges=false};
        };
        tray.ContextMenuStrip=trayMenu;
        tray.MouseClick += delegate(object sender,Forms.MouseEventArgs e) { if(e.Button==Forms.MouseButtons.Left) Open(Forms.Screen.FromPoint(Forms.Cursor.Position)); };
        tray.Visible=true;
        window.Closed += delegate { tray.Visible=false; tray.Icon.Dispose(); tray.Dispose(); trayMenu.Dispose(); };
        TrackOutsideClicks();
        SetupFormatting();
        var menu = new ContextMenu();
        SetupNoteMenu(menu);
        var exit = new MenuItem { Header = "Quit CornerNote" };
        exit.Click += delegate { if (Flush()) { quitting = true; window.Close(); } };
        menu.Items.Add(exit);
        var more = Part<Button>("more");
        more.Click += delegate { ShowMenu(menu,more); };
        EnableSurfaceDrag();
        window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Sidebar(true); search.Focus(); search.SelectAll(); }
            else if (e.Key == Key.Escape) { e.Handled = true; HideNote(); }
            else if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; NewNote(); }
            else if (e.Key == Key.Enter && title.IsKeyboardFocused) { e.Handled = true; body.Focus(); }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Flush(); }
        };
        window.Closing += delegate(object sender, CancelEventArgs e) {
            if (!quitting) { e.Cancel = true; HideNote(); }
        };
        window.Closed += delegate { poll.Stop(); save.Stop(); themeTimer.Stop(); };
        if (Application.Current != null)
            Application.Current.SessionEnding += delegate(object sender, SessionEndingCancelEventArgs e) { quitting = Flush(); e.Cancel = !quitting; };
    }
    System.Drawing.Color DrawingColor(string key) {
        var c=((SolidColorBrush)window.Resources[key]).Color;
        return System.Drawing.Color.FromArgb(c.A,c.R,c.G,c.B);
    }
    sealed class TrayColors : Forms.ProfessionalColorTable {
        readonly System.Drawing.Color hover,edge;
        public TrayColors(System.Drawing.Color h,System.Drawing.Color e){hover=h;edge=e;}
        public override System.Drawing.Color MenuItemSelected { get {return hover;} }
        public override System.Drawing.Color MenuItemBorder { get {return hover;} }
        public override System.Drawing.Color MenuBorder { get {return edge;} }
    }
    void StyleMenu(ContextMenu menu) {
        menu.Resources.MergedDictionaries.Clear();
        menu.Resources.MergedDictionaries.Add(window.Resources);
        menu.Style=(Style)window.Resources["noteMenu"];
        menu.Resources[typeof(MenuItem)]=window.Resources["actionRow"];
        menu.SetResourceReference(Control.BackgroundProperty,"Chrome");
        menu.SetResourceReference(Control.ForegroundProperty,"Ink");
    }
    void InstallEditMenu(TextBoxBase input) {
        var menu=new ContextMenu();
        input.ContextMenu=menu;
        StyleMenu(menu);
        menu.Opened+=delegate {
            menu.Items.Clear();
            if(input==body && !body.IsReadOnly) {
                var error=body.GetSpellingError(body.CaretPosition);
                if(error!=null) foreach(var suggestion in error.Suggestions) {
                    string replacement=suggestion;
                    ActionItem(menu,replacement,delegate {error.Correct(replacement);});
                }
                if(menu.Items.Count>0) menu.Items.Add(new Separator());
            }
            foreach(var command in new[]{ApplicationCommands.Cut,ApplicationCommands.Copy,ApplicationCommands.Paste,
                                          ApplicationCommands.SelectAll}) {
                var gesture=command.InputGestures.Count>0 ? command.InputGestures[0] as KeyGesture : null;
                menu.Items.Add(new MenuItem {Header=command.Text,Command=command,CommandTarget=input,
                    InputGestureText=gesture==null?"":gesture.GetDisplayStringForCulture(System.Globalization.CultureInfo.CurrentCulture)});
            }
        };
        // WPF suppresses opening an initially empty context menu.
        menu.Items.Add(new MenuItem {Header="Copy"});
    }
    void ShowMenu(ContextMenu menu, Button button) {
        StyleMenu(menu);
        menu.VerticalOffset=4;


        menu.PlacementTarget = button; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true;
    }
    void RefreshTheme() {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        bool light = !object.Equals(Microsoft.Win32.Registry.GetValue(key,"AppsUseLightTheme",1),0);
        if (lightTheme == light) return;
        lightTheme = light;
        ApplyPalette(light);
    }
    void ApplyPalette(bool light) {
        PaletteBrush("Paper",light ? "#FFFFFF" : "#1E1E20");
        PaletteBrush("Chrome",light ? "#F0EDF0" : "#302E32");
        PaletteBrush("Edge",light ? "#D4D0D5" : "#48464A");
        PaletteBrush("Ink",light ? "#29282B" : "#F2F0F3");
        PaletteBrush("Muted",light ? "#777479" : "#AAA7AE");
        PaletteBrush("Hover",light ? "#DDD9DF" : "#49464C");
        PaletteBrush("Glass",light ? "#EEF2F1F3" : "#EB242428");
        PaletteBrush("RowSelection",light ? "#DFDEE1" : "#47464B");
    }
    void PaletteBrush(string key,string hex) {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze(); window.Resources[key] = brush;
    }
    void StylePin() {
        var icon = Part<System.Windows.Shapes.Path>("pinIcon");
        icon.Fill = window.Topmost ? Brushes.Goldenrod : Brushes.Transparent;
        Part<Button>("pin").ToolTip = window.Topmost ? "Unpin note" : "Keep note on top";
    }
    void SetStamp(DateTime time) { stamp.Text = time.ToString("MMMM d, yyyy") + "  ·  " + time.ToShortTimeString(); }
    void UpdateHints() {
        Part<TextBlock>("titleHint").Visibility = title.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        Part<TextBlock>("bodyHint").Visibility = BodyText.Length == 0 ? Visibility.Visible : Visibility.Hidden;
    }
    void Changed(object sender, TextChangedEventArgs e) {
        if (loading) return;
        dirty = true; saveBlocked = false; UpdateHints(); save.Stop(); save.Start();
    }
    bool Flush() {
        if (!dirty) return true;
        string temp = path + ".tmp";
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string content=BodyText;
            File.WriteAllText(temp,title.Text + Environment.NewLine + content,new UTF8Encoding(false));
            StoreFormatting();
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
            dirty = false;
            SetStamp(DateTime.Now);
            UpdateCurrentRow(content);
            saveBlocked = false;
            return true;
        } catch (IOException) { stamp.Text = "Save failed · Ctrl+S to retry"; }
          catch (UnauthorizedAccessException) { stamp.Text = "Folder is read-only · copy your note"; }
        saveBlocked = true;
        return false;
    }
    void CheckCorner() {
        var pointer = Forms.Cursor.Position;
        var monitor = Forms.Screen.FromPoint(pointer);
        var bounds = monitor.Bounds;
        if (pointer.X > bounds.Left + 2 || pointer.Y > bounds.Top + 2 || Forms.Control.MouseButtons != Forms.MouseButtons.None) {
            dwell.Reset(); latched = false; return;
        }
        if (cornerMonitor != monitor.DeviceName) { dwell.Reset(); latched = false; cornerMonitor = monitor.DeviceName; }
        if (!dwell.IsRunning) dwell.Start();
        if (!latched && dwell.ElapsedMilliseconds >= 180) { latched = true; Open(monitor); }
    }
    void Open(Forms.Screen monitor) {
        bool reveal = !window.IsVisible || motionClosing;
        IntPtr handle = new WindowInteropHelper(window).EnsureHandle();
        RefreshTheme();
        IntPtr previous = GetForegroundWindow();
        PositionSurface(monitor);
        if (reveal) AnimateWindow(true,monitor);
        else if (!animating) SetPose(1,1,restX,restY);
        window.Show();
        if (GetForegroundWindow() != handle) {
            uint foreground = GetWindowThreadProcessId(GetForegroundWindow(),IntPtr.Zero);
            uint callingThread = GetCurrentThreadId();
            bool attached = foreground != 0 && callingThread != foreground && AttachThreadInput(callingThread,foreground,true);
            try {
                BringWindowToTop(handle);
                SetForegroundWindow(handle);
                window.Activate();
                if (GetForegroundWindow() == handle) SetFocus(handle);
            }
            finally { if (attached) AttachThreadInput(callingThread,foreground,false); }
        }
        // Windows can reject activation by a background process even after the input
        // queues are joined. Release the foreground lock only for the corner gesture.
        if (previous != IntPtr.Zero && GetForegroundWindow() == previous && previous != handle &&
            Keyboard.Modifiers == ModifierKeys.None && Forms.Control.MouseButtons == Forms.MouseButtons.None) {
            keybd_event(0x12,0,0,UIntPtr.Zero);
            keybd_event(0x12,0,2,UIntPtr.Zero);
            SetForegroundWindow(handle);
            window.Activate();
        }
        Control field = current == null || trash ? (Control)search :
            title.Text.Length == 0 && BodyText.Length == 0 ? (Control)title : body;
        FocusManager.SetFocusedElement(window,field);
        field.Focus();
        Keyboard.Focus(field);
    }
    void HideNote() {
        if (motionClosing || !window.IsVisible || !Flush()) return;
        AnimateWindow(false,Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle));
    }
}
