using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Program {
    [DllImport("user32")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32")] internal static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32")] internal static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [STAThread] static void Main() {
        bool first;
        using (var single = new Mutex(true, @"Local\Topline.StatusBar", out first)) {
            if (!first) return;
            SetProcessDpiAwarenessContext((IntPtr)(-4));
            Application.EnableVisualStyles();
            using (var bar = new Bar()) Application.Run();
        }
    }
}

class Overlay : Form {
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; }
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }
    public Overlay() {
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.Black;
        ForeColor = Color.White;
    }
    protected static void LabelAt(Graphics g, string value, RectangleF box, float size, bool center) {
        using (var font = new Font("Segoe UI", size, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = center ? StringAlignment.Center : StringAlignment.Near,
                LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) {
            g.DrawString(value, font, Brushes.White, box, format);
        }
    }
}

class Bar : Overlay {
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly PanelWindow panel;
    readonly RectangleF[] cells = new RectangleF[6];
    readonly Stopwatch watch = Stopwatch.StartNew();
    long refreshAt, last;
    Screen screen;
    float scale = 1, reveal;
    int hover = -1;
    internal int selected = -1, level;
    internal bool muted, hasAudio, wifi;
    internal string battery = "", power = "", wireless = "";
    internal DateTime now;
    internal readonly string[] titles = {"Wi-Fi", "Battery", "Volume", "Notifications", "Date", "Time"};
    public Bar() {
        Text = "Topline";
        panel = new PanelWindow(this);
        timer.Interval = 32;
        timer.Tick += delegate { TickBar(); };
        timer.Start();
    }
    internal void ReadStatus() {
        now = DateTime.Now;
        var p = SystemInformation.PowerStatus;
        bool absent = p.BatteryChargeStatus != BatteryChargeStatus.Unknown &&
                      (p.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0;
        battery = !absent && p.BatteryLifePercent >= 0 && p.BatteryLifePercent <= 1 ?
            Math.Round(p.BatteryLifePercent * 100) + "%" : "—";
        power = absent ? "No battery installed" : p.PowerLineStatus == PowerLineStatus.Online ?
            "Connected to power" : p.PowerLineStatus == PowerLineStatus.Offline ? "On battery power" : "Power status unavailable";
        try {
            var adapters = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211).ToArray();
            wifi = adapters.Any(n => n.OperationalStatus == OperationalStatus.Up);
            wireless = wifi ? "Connected" : adapters.Length > 0 ? "Disconnected" : "No Wi-Fi adapter";
        } catch (NetworkInformationException) { wireless = "Status unavailable"; wifi = false; }
        hasAudio = Audio.Use(v => { float value; v.GetMasterVolumeLevelScalar(out value);
            level = (int)Math.Round(value * 100); v.GetMute(out muted); });
        panel.Invalidate();
        Invalidate();
    }
    void TickBar() {
        Point cursor = Cursor.Position;
        var target = Screen.FromPoint(cursor);
        bool edge = cursor.Y == target.Bounds.Top;
        if (!Visible && !edge) return;
        if (edge && (!Visible || target.DeviceName != screen.DeviceName)) {
            ClosePanel();
            screen = target;
            Bounds = new Rectangle(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, 1);
            scale = Program.GetDpiForWindow(Handle) / 96f;
            reveal = 0;
            Show();
        }
        long ms = watch.ElapsedMilliseconds;
        bool inside = edge || Bounds.Contains(cursor) || (panel.Visible && panel.Bounds.Contains(cursor));
        if (!inside) ClosePanel();
        float step = Math.Min(40, ms-last) / 140f;
        last = ms;
        float next = Math.Max(0, Math.Min(1, reveal + (inside ? step : -step)));
        if (next == 0 && !inside) { Hide(); reveal = 0; return; }
        reveal = next;
        Height = Math.Max(1, (int)Math.Round(26 * scale * reveal));
        if (ms >= refreshAt || now == default(DateTime)) { ReadStatus(); refreshAt = ms + 1000; }
        int hit = Bounds.Contains(cursor) ? Hit(PointToClient(cursor)) : -1;
        if (hover != hit) { hover = hit; Invalidate(); }
        timer.Interval = reveal > 0 && reveal < 1 ? 15 : 32;
    }
    int Hit(Point point) {
        for (int i=0; i<cells.Length; i++) if (cells[i].Contains(point.X / scale, 13)) return i;
        return -1;
    }
    internal void ClosePanel() { panel.Hide(); selected = -1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) {
        int hit = Hit(e.Location);
        if (e.Button == MouseButtons.Right) hit = 6;
        if (hit < 0 || hit == selected) { ClosePanel(); return; }
        selected = hit;
        int right = hit == 6 ? e.X + Left : Left + (int)(cells[hit].Right * scale);
        int w = (int)(238 * scale);
        panel.Bounds = new Rectangle(Math.Max(Left, Math.Min(Right-w, right-w)), Top+(int)Math.Round(26*scale), w, (int)(112*scale));
        panel.ScaleFactor = scale;
        panel.Show(this);
        panel.Invalidate();
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.TranslateTransform(0, Height - 26 * scale);
        g.ScaleTransform(scale,scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        string[] labels = {"", battery, "", "", now.ToString("ddd, MMM d"), now.ToShortTimeString()};
        float x = Width / scale - 8;
        using (var font = new Font("Segoe UI", 12, GraphicsUnit.Pixel))
        for (int i=5; i>=0; i--) {
            float width = i>=4 ? g.MeasureString(labels[i], font).Width+12 :
                          i==1 ? 33+g.MeasureString(battery,font).Width : 33;
            x -= width;
            cells[i] = new RectangleF(x,0,width,26);
            if (i==hover || i==selected) using (var brush = new SolidBrush(Color.FromArgb(48,48,48)))
                g.FillRectangle(brush,x,2,width,22);
            if (i>=4) LabelAt(g, labels[i], cells[i],12,true);
            else {
                var state = g.Save(); g.TranslateTransform(x+8,5); DrawIcon(g,i); g.Restore(state);
                if (i==1) LabelAt(g,battery,new RectangleF(x+29,0,width-29,26),12,false);
            }
        }
    }
    void DrawIcon(Graphics g, int index) {
        using (var pen = new Pen(Color.White,1.45f) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round }) {
            if (index==0) {
                for (int r=4; r<=12; r+=4) g.DrawArc(pen,8-r,14-r,2*r,2*r,228,84);
                g.FillEllipse(Brushes.White,7,13,2,2);
                if (!wifi) g.DrawLine(pen,1,1,15,15);
            } else if (index==1) {
                g.DrawRectangle(pen,0,4,16,9); g.DrawLine(pen,18,7,18,10);
                int pct;
                if (int.TryParse(battery.TrimEnd('%'),out pct)) g.FillRectangle(Brushes.White,2,6,12*pct/100f,5);
            } else if (index==2) {
                g.FillPolygon(Brushes.White,new Point[]{new Point(0,6),new Point(4,6),new Point(9,2),new Point(9,15),new Point(4,11),new Point(0,11)});
                if (muted || !hasAudio || level==0) { g.DrawLine(pen,12,6,16,10); g.DrawLine(pen,16,6,12,10); }
                else { g.DrawArc(pen,6,4,8,9,-52,104); if(level>45) g.DrawArc(pen,3,1,15,15,-48,96); }
            } else {
                using (var path = new GraphicsPath()) {
                    path.AddBezier(2,12,5,10,2,3,8,3); path.AddBezier(8,3,14,3,11,10,14,12);
                    path.CloseFigure(); g.DrawPath(pen,path);
                }
                g.DrawArc(pen,6,12,4,3,12,156);
            }
        }
    }
    protected override void Dispose(bool disposing) {
        if (disposing) { timer.Dispose(); panel.Dispose(); }
        base.Dispose(disposing);
    }
}

class PanelWindow : Overlay {
    readonly Bar bar;
    internal float ScaleFactor = 1;
    public PanelWindow(Bar owner) { bar = owner; Text = "Topline panel"; BackColor = Color.FromArgb(24,24,24); }
    string Detail() {
        switch (bar.selected) {
            case 0: return bar.wireless;
            case 1: return bar.battery + "   " + bar.power;
            case 2: return !bar.hasAudio ? "No audio output" : (bar.muted ? "Muted   " : "Output   ") + bar.level + "%";
            case 3: return "Windows notification center";
            case 4: return bar.now.ToString("dddd, MMMM d");
            case 5: return bar.now.ToLongTimeString();
            default: return "Topline is running";
        }
    }
    string[] Actions() {
        switch (bar.selected) {
            case 0: return new[]{"Wi-Fi settings"};
            case 1: return new[]{"Power & battery"};
            case 2: return bar.hasAudio ? new[]{"−",bar.muted?"Unmute":"Mute","+"} : new[]{"Sound settings"};
            case 3: case 4: return new[]{bar.selected==3?"Open notifications":"Open calendar"};
            case 5: return new[]{"Date & time settings"};
            default: return new[]{"Quit Topline"};
        }
    }
    RectangleF Button(int i,int count) {
        float width = 214f/count;
        return new RectangleF(12+i*width,71,width-3,29);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.ScaleTransform(ScaleFactor, ScaleFactor);
        LabelAt(g,bar.selected>=0 && bar.selected<6 ? bar.titles[bar.selected] : "Topline",new RectangleF(14,9,210,23),16,false);
        LabelAt(g,Detail(),new RectangleF(14,33,215,26),13,false);
        string[] actions = Actions();
        for (int i=0; i<actions.Length; i++) {
            RectangleF r = Button(i,actions.Length);
            using (var brush=new SolidBrush(Color.FromArgb(53,53,53))) g.FillRectangle(brush,r);
            LabelAt(g,actions[i],r,13,true);
        }
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        if (e.Button != MouseButtons.Left) return;
        int count = Actions().Length;
        for (int i=0; i<count; i++) {
            if (!Button(i,count).Contains(e.X/ScaleFactor,e.Y/ScaleFactor)) continue;
            int id = bar.selected;
            if (id==2 && count==3) {
                Audio.Use(v => { if (i==1) { bool mute; v.GetMute(out mute); v.SetMute(!mute,IntPtr.Zero); }
                    else { float level; v.GetMasterVolumeLevelScalar(out level);
                        v.SetMasterVolumeLevelScalar(Math.Max(0,Math.Min(1,level+(i==0?-.05f:.05f))),IntPtr.Zero); } });
                bar.ReadStatus(); return;
            }
            bar.ClosePanel();
            if (id==6) { Application.ExitThread(); return; }
            if (id==3 || id==4) {
                Program.keybd_event(0x5B,0,0,UIntPtr.Zero); Program.keybd_event(0x4E,0,0,UIntPtr.Zero);
                Program.keybd_event(0x4E,0,2,UIntPtr.Zero); Program.keybd_event(0x5B,0,2,UIntPtr.Zero);
            } else {
                string uri = id==0?"network-wifi":id==1?"powersleep":id==2?"sound":"dateandtime";
                Process.Start(new ProcessStartInfo("ms-settings:"+uri){UseShellExecute=true});
            }
            return;
        }
    }
}
