using System;
using System.Windows.Media.Animation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

partial class CornerNote {
    bool motionClosing, animating;
    double restX,restY;
    FrameworkElement surface;
    readonly ScaleTransform scale = new ScaleTransform();
    readonly TranslateTransform travel = new TranslateTransform();
    int motionVersion;
    readonly TranslateTransform hintOffset = new TranslateTransform();

    void AlignBodyHint(object sender,EventArgs args) {
        var hint = Part<TextBlock>("bodyHint");
        if (!body.IsVisible || hint.Visibility != Visibility.Visible || !body.IsArrangeValid) return;
        var start = body.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        if (start == null || !start.HasValidLayout) return;
        var caret = start.GetCharacterRect(LogicalDirection.Forward);
        if (caret.IsEmpty) return;
        // Character rectangles are relative to the RichTextBox, including its text inset.
        double x = Math.Ceiling(caret.Left)+2;
        if (hint.RenderTransform != hintOffset) hint.RenderTransform=hintOffset;
        if (hintOffset.X != x) hintOffset.X=x;
    }
    void PositionSurface(Forms.Screen monitor) {
        var handle=new WindowInteropHelper(window).EnsureHandle();
        var bounds=monitor.Bounds;
        var area=monitor.WorkingArea;
        RectPixels old;
        GetWindowRect(handle,out old);
        if (old.Left!=bounds.Left || old.Top!=bounds.Top || old.Right!=area.Right || old.Bottom!=area.Bottom)
            SetWindowPos(handle,IntPtr.Zero,bounds.Left,bounds.Top,area.Right-bounds.Left,area.Bottom-bounds.Top,0x14);
        var dpi=HwndSource.FromHwnd(handle).CompositionTarget.TransformToDevice;
        if (surface==null) {
            surface=Part<FrameworkElement>("motionHost");
            surface.HorizontalAlignment=HorizontalAlignment.Left;
            surface.VerticalAlignment=VerticalAlignment.Top;
            var transforms=new TransformGroup();
            transforms.Children.Add(scale); transforms.Children.Add(travel);
            surface.RenderTransform=transforms;
            window.Closed += delegate { DisposeAnimation(); };
        }
        var width=Math.Min(area.Width/dpi.M11*.78,1000);
        var height=Math.Min(area.Height/dpi.M22*.78,650);
        if(expanded) {
            double factor=Math.Min(1.20,Math.Min(area.Width/dpi.M11*.92/width,area.Height/dpi.M22*.92/height));
            width*=factor; height*=factor;
        }
        surface.Width=width-surface.Margin.Left-surface.Margin.Right;
        surface.Height=height-surface.Margin.Top-surface.Margin.Bottom;
        restX=(area.Left-bounds.Left)/dpi.M11+(area.Width/dpi.M11-width)/2;
        restY=(area.Top-bounds.Top)/dpi.M22+(area.Height/dpi.M22-height)/2;
        if (surface.CacheMode==null || ((BitmapCache)surface.CacheMode).RenderAtScale!=dpi.M11)
            surface.CacheMode=new BitmapCache {RenderAtScale=dpi.M11};
    }
    void EnableSurfaceDrag() {
        var header=Part<Border>("header");
        Point initial=new Point();
        double startX=0,startY=0;
        header.MouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e) {
            if(animating || expanded)return;
            initial=e.GetPosition(window); startX=restX; startY=restY;
            header.CaptureMouse();
        };
        header.MouseMove+=delegate(object sender,System.Windows.Input.MouseEventArgs e) {
            if(!header.IsMouseCaptured)return;
            var delta=e.GetPosition(window)-initial;
            restX=Math.Max(0,Math.Min(window.ActualWidth-surface.ActualWidth-10,startX+delta.X));
            restY=Math.Max(0,Math.Min(window.ActualHeight-surface.ActualHeight-10,startY+delta.Y));
            travel.X=restX; travel.Y=restY;
        };
        header.MouseLeftButtonUp+=delegate { if(header.IsMouseCaptured)header.ReleaseMouseCapture(); };
    }
    void SetPose(double sx,double sy,double x,double y) {
        scale.ScaleX=sx; scale.ScaleY=sy; travel.X=x; travel.Y=y;
    }
    void StopZoom() {
        ++motionVersion;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        travel.BeginAnimation(TranslateTransform.XProperty,null);
        travel.BeginAnimation(TranslateTransform.YProperty,null);
    }
    bool zooming;
    Rect zoomFrom, zoomTo;

    Rect ZoomBounds(double time) {
        double t = Smooth(0, 1, time);
        return new Rect(zoomFrom.X + (zoomTo.X - zoomFrom.X) * t,
                        zoomFrom.Y + (zoomTo.Y - zoomFrom.Y) * t,
                        zoomFrom.Width + (zoomTo.Width - zoomFrom.Width) * t,
                        zoomFrom.Height + (zoomTo.Height - zoomFrom.Height) * t);
    }

    void InterruptZoom() {
        if (!zooming) return;
        Rect bounds = ZoomBounds(genieClock.Elapsed.TotalMilliseconds / durationMs);
        RemoveSheet();
        SetPose(bounds.Width / surface.Width, bounds.Height / surface.Height,
                bounds.X - surface.Margin.Left, bounds.Y - surface.Margin.Top);
    }

    // A single rectangular strip is enough for a centered resize. Both axes
    // follow one curve so that the center stays fixed through the transition.
    void BuildZoomFrames() {
        int index = 0;
        for (int i = 0; i < SampleCount; ++i) {
            Rect bounds = ZoomBounds((double)i / (SampleCount - 1));
            float left = (float)(bounds.Left * dpiScale);
            float right = (float)(bounds.Right * dpiScale);
            edges[index++] = left;
            edges[index++] = right;
            edges[index++] = (float)(bounds.Top * dpiScale);
            edges[index++] = left;
            edges[index++] = right;
            edges[index++] = (float)(bounds.Bottom * dpiScale);
            opacity[i] = 1;
        }
    }

    void AnimateZoom() {
        if (SystemParameters.ClientAreaAnimation && (RenderCapability.Tier >> 16) != 0) {
            zoomFrom = new Rect(travel.X + surface.Margin.Left, travel.Y + surface.Margin.Top,
                                surface.Width * scale.ScaleX, surface.Height * scale.ScaleY);
            zoomTo = new Rect(restX + surface.Margin.Left, restY + surface.Margin.Top,
                              surface.Width, surface.Height);
            zooming = true;
            durationMs = FullDuration;
            if (TryCompose(false)) {
                SetPose(1, 1, restX, restY);
                return;
            }
            zooming = false;
        }
        int version=++motionVersion;
        animating=true;
        var duration=TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 190 : 0);
        Animate(scale,ScaleTransform.ScaleXProperty,1,duration,new QuadraticEase{EasingMode=EasingMode.EaseOut},null);
        Animate(scale,ScaleTransform.ScaleYProperty,1,duration,new CubicEase{EasingMode=EasingMode.EaseOut},null);
        Animate(travel,TranslateTransform.XProperty,restX,duration,new CubicEase{EasingMode=EasingMode.EaseOut},null);
        Animate(travel,TranslateTransform.YProperty,restY,duration,new QuadraticEase{EasingMode=EasingMode.EaseOut},delegate {
            if(version==motionVersion) animating=false;
        });
    }
    static void Animate(Animatable target,DependencyProperty property,double to,
                        TimeSpan duration,EasingFunctionBase easing,EventHandler completed) {
        double from=(double)target.GetValue(property);
        // Install the final base value before the clock starts: its expiration
        // leaves the identical pose in place, including while the window is hidden.
        target.SetValue(property,to);
        var animation=new DoubleAnimation(from,to,duration){EasingFunction=easing,FillBehavior=FillBehavior.Stop};
        if(completed!=null)animation.Completed+=completed;
        target.BeginAnimation(property,animation);
    }
}
