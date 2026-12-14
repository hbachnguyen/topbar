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
        SetupSoftMotion();
        RefreshTheme();
        window.SourceInitialized += delegate {
            var h = new WindowInteropHelper(window).Handle;
            SetWindowLong(h,-20,(GetWindowLong(h,-20) & ~0x40000) | 0x80);
        };
        themeTimer.Interval = TimeSpan.FromSeconds(1);
        themeTimer.Tick += delegate { if (window.IsVisible) RefreshTheme(); };
        window.IsVisibleChanged += delegate { if(window.IsVisible)themeTimer.Start(); else themeTimer.Stop(); };
        InitializeLibrary(file);
        title.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
            if (e.ClickCount != 3) return;
            title.Focus();
            title.SelectAll();
            e.Handled = true;
        };
        if(Application.Current!=null) Application.Current.Resources.MergedDictionaries.Add(window.Resources);
        foreach(var input in new System.Windows.Controls.Primitives.TextBoxBase[]{title,body,search}) InstallEditMenu(input);
        body.LayoutUpdated += AlignBodyHint;
        title.TextChanged += Changed; body.TextChanged += Changed;
        save.Interval = TimeSpan.FromMilliseconds(450);
        save.Tick += delegate { save.Stop(); Flush(); };
        poll.Interval = TimeSpan.FromMilliseconds(60);
        poll.Tick += delegate {
            if (!expanded && window.IsVisible && !motionClosing && !saveBlocked) {
                IntPtr foreground = GetForegroundWindow();
                uint owner;
                // Shell overlays can take the foreground while WPF still reports IsActive.
                if (foreground == IntPtr.Zero || (WindowProcess(foreground,out owner) != 0 && owner != processId)) HideNote();
            }
            CheckCorner();
        };
        poll.Start();
        window.Topmost = true;
        StylePin();
        Part<Button>("pin").Click += delegate { window.Topmost = !window.Topmost; StylePin(); };
        Part<Button>("dismiss").Click += delegate { HideNote(); };
        Part<Button>("minimize").Click += delegate { if(expanded) SystemCommands.MinimizeWindow(window); else HideNote(); };
        Part<Button>("zoom").Click += delegate { ToggleExpandedNote(); };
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
        finishTimer.Tick += EndComposition;
        TrackOutsideClicks();
        SetupFormatting();
        SetupHistory();
        SetupImages();
        SetupCommands();
        SetupLinks();
        new CaretGlide(title);
        new CaretGlide(body);
        Part<Button>("history").Click += delegate { ShowHistory(); };
        var menu = new ContextMenu();
        SetupNoteMenu(menu);
        var exit = new MenuItem { Header = "Quit CornerNote" };
        exit.Click += delegate { if (Flush()) { quitting = true; window.Close(); } };
        menu.Items.Add(exit);
        var more = Part<Button>("more");
        more.Click += delegate { ShowMenu(menu,more); };
        EnableSurfaceDrag();
        window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
            if (HandleEditorKey(e)) return;
            if (expanded && e.Key==Key.Escape) { e.Handled=true; HideNote(); return; }
            if (Part<Border>("historyLayer").IsVisible) { if(e.Key==Key.Escape){e.Handled=true; CloseHistory();} return; }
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
        PaletteBrush("LinkInk",light ? "#976000" : "#EBC363");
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
        var first=body.Document.Blocks.FirstBlock as System.Windows.Documents.Paragraph;
        bool empty=body.Document.Blocks.FirstBlock==null ||
            (first!=null && first.NextBlock==null && ParagraphText(first).Length==0);
        Part<TextBlock>("bodyHint").Visibility = empty ? Visibility.Visible : Visibility.Hidden;
    }
    void Changed(object sender, TextChangedEventArgs e) {
        if (loading) return;
        revisionPending=true; editTime=DateTimeOffset.Now;
        dirty = true; saveBlocked = false; UpdateHints(); save.Stop(); save.Start();
    }
    bool Flush() {
        if (!dirty) return true;
        string temp = path + ".tmp";
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var stored=ForStorage(body.Document);
            string content=PlainText(stored);
            File.WriteAllText(temp,title.Text + Environment.NewLine + content,new UTF8Encoding(false));
            StoreFormatting(stored);
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
            if(revisionPending) SaveRevision(stored);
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
        IntPtr handle = new WindowInteropHelper(window).EnsureHandle();
        IntPtr previous = GetForegroundWindow();
        if (expanded) {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            ActivateNote(handle, previous);
            return;
        }
        bool reveal = !window.IsVisible || motionClosing;
        if(reveal && !revisionPending) BeginVisit();
        RefreshTheme();
        PositionSurface(monitor);
        if (reveal) surface.Opacity = 0;
        window.Show();
        if (reveal) AnimateWindow(true,monitor);
        else if (!animating) SetPose(1,1,restX,restY);
        ActivateNote(handle, previous);
        Control field = current == null || trash ? (Control)search :
            title.Text.Length == 0 && BodyText.Length == 0 ? (Control)title : body;
        FocusManager.SetFocusedElement(window,field);
        field.Focus();
        Keyboard.Focus(field);
    }
    void ActivateNote(IntPtr handle, IntPtr previous) {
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
    }
    [ComImport,Guid("56FDF344-FD6D-11D0-958A-006097C9A090"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList {
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
    }
    [ComImport,Guid("56FDF342-FD6D-11D0-958A-006097C9A090")]
    class ShellTaskbar {}
    void UpdateTaskbar(IntPtr hwnd,bool show) {
        ITaskbarList taskbar=null;
        try {
            taskbar=(ITaskbarList)new ShellTaskbar(); taskbar.HrInit();
            if(show) taskbar.AddTab(hwnd); else taskbar.DeleteTab(hwnd);
        } catch(COMException) { /* Explorer may be restarting; the window styles still apply. */ }
        finally { if(taskbar!=null) Marshal.ReleaseComObject(taskbar); }
    }
    bool previousTopmost;
    // Use native taskbar styles and UpdateTaskbar in both directions. Switching
    // WPF's ShowInTaskbar hides and re-shows the window during the resize.
    void ToggleExpandedNote() {
        InterruptZoom();
        if (genieClock.IsRunning) RemoveSheet();
        bool returning=expanded;
        if(!returning) { previousTopmost=window.Topmost; expanded=true; }
        double oldWidth=surface.Width*scale.ScaleX,oldHeight=surface.Height*scale.ScaleY;
        double oldX=travel.X,oldY=travel.Y;
        StopZoom();
        var h=new WindowInteropHelper(window).Handle;
        var monitor=Forms.Screen.FromHandle(h);
        if(returning) ResetExpandedWindow(monitor);
        else {
            PositionSurface(monitor);
            window.Topmost=false;
            SetWindowLong(h,-20,(GetWindowLong(h,-20)&~0x80)|0x40000);
            UpdateTaskbar(h,true);
        }
        SetPose(oldWidth/surface.Width,oldHeight/surface.Height,oldX,oldY);
        AnimateZoom();
        window.Activate(); StylePin();
    }
    void ResetExpandedWindow(Forms.Screen monitor) {
        expanded=false;
        UpdateTaskbar(new WindowInteropHelper(window).Handle,false);
        var h=new WindowInteropHelper(window).Handle;
        SetWindowLong(h,-20,(GetWindowLong(h,-20)&~0x40000)|0x80);
        PositionSurface(monitor);
        SetPose(.02,.035,0,0);
        window.Topmost=previousTopmost; StylePin();
    }
    void HideNote() {
        if (pickingImage) return;
        CloseLink();
        CloseCommands();
        ClosePhoto();
        if(Part<Border>("historyLayer").IsVisible) CloseHistory();
        if (motionClosing || !window.IsVisible || !Flush()) return;
        AnimateWindow(false,Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle));
    }
}
