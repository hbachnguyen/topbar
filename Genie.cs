using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Forms = System.Windows.Forms;

partial class CornerNote {
    // A single textured mesh shares the boundaries between adjacent strips.
    const int StripCount = 88;
    readonly Stopwatch genieClock = new Stopwatch();
    readonly MeshGeometry3D sheet = new MeshGeometry3D();
    readonly Point3D[] vertices = new Point3D[(StripCount + 1) * 2];
    Viewport3D viewport;
    BitmapCacheBrush paper;
    Forms.Screen genieMonitor;
    double contraction, startContraction, durationMs, elapsedMs;
    Rect sourceBounds;

    void CreateSheet() {
        var texture = new PointCollection();
        var indices = new Int32Collection();
        for (int i = 0; i <= StripCount; ++i) {
            double v = (double)i / StripCount;
            texture.Add(new Point(0, v));
            texture.Add(new Point(1, v));
            if (i == StripCount) break;
            int j = 2 * i;
            indices.Add(j); indices.Add(j + 2); indices.Add(j + 1);
            indices.Add(j + 1); indices.Add(j + 2); indices.Add(j + 3);
        }
        texture.Freeze();
        indices.Freeze();
        sheet.TextureCoordinates = texture;
        sheet.TriangleIndices = indices;
        paper = new BitmapCacheBrush();
        var model = new GeometryModel3D(sheet, new DiffuseMaterial(paper));
        viewport = new Viewport3D {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false, Visibility = Visibility.Collapsed
        };
        viewport.Children.Add(new ModelVisual3D { Content = new AmbientLight(Colors.White) });
        viewport.Children.Add(new ModelVisual3D { Content = model });
        ((Grid)window.Content).Children.Add(viewport);
    }

    static double Smooth(double from, double to, double value) {
        double x = Math.Max(0, Math.Min(1, (value - from) / (to - from)));
        return x * x * (3 - 2 * x);
    }

    void Shape(double p) {
        double funnel = Smooth(0, .55, p);
        // Reflect the Dock funnel vertically. The top is pulled in first, and
        // each edge converges independently on the same 8-DIP corner target.
        for (int i = 0; i <= StripCount; i++) {
            double v = (double)i / StripCount;
            double y = sourceBounds.Top + v * sourceBounds.Height;
            y += (8 * v - y) * Smooth(.05 + .35 * v, 1, p);
            double pull = funnel * (1 - Smooth(0, sourceBounds.Bottom, y));
            double left = sourceBounds.Left * (1 - pull);
            double right = sourceBounds.Right * (1 - pull) + 8 * pull;
            vertices[2 * i] = new Point3D(left, -y, 0);
            vertices[2 * i + 1] = new Point3D(right, -y, 0);
        }
    }

    void DrawSheet(double distance) {
        contraction = distance;
        double p = FunnelAt(distance);
        Shape(p);
        sheet.Positions = new Point3DCollection(vertices);
        viewport.Opacity = 1 - Smooth(.8, 1, p);
    }

    const int SampleCount = 33;
    const double FullDuration = 330;
    readonly DispatcherTimer finishTimer = new DispatcherTimer(DispatcherPriority.Render);
    bool composing, unavailable, compositorCreated;
    int bitmapWidth, bitmapHeight;
    double dpiScale;
    byte[] pixels;
    readonly float[] edges = new float[SampleCount * (StripCount + 1) * 3];
    readonly float[] opacity = new float[SampleCount];
    readonly double[] arcLengths = new double[129];

    [DllImport("CornerNote.Motion.dll", ExactSpelling=true)]
    static extern int PlayGenie(IntPtr owner, byte[] image, int width, int height,
        float[] mesh, int strips, int samples, float[] alpha, double seconds);
    [DllImport("CornerNote.Motion.dll", ExactSpelling=true)]
    static extern void StopGenie(bool dispose);

    void CaptureNote() {
        var note = Part<Grid>("noteSurface");
        window.UpdateLayout();
        dpiScale = ((BitmapCache)surface.CacheMode).RenderAtScale;
        bitmapWidth = (int)Math.Round(note.ActualWidth * dpiScale);
        bitmapHeight = (int)Math.Round(note.ActualHeight * dpiScale);
        if (bitmapWidth <= 0 || bitmapHeight < StripCount) return;
        var bitmap = new RenderTargetBitmap(bitmapWidth, bitmapHeight,
            96 * dpiScale, 96 * dpiScale, PixelFormats.Pbgra32);
        bitmap.Render(note);
        int bytes = bitmapWidth * bitmapHeight * 4;
        if (pixels == null || pixels.Length != bytes) pixels = new byte[bytes];
        bitmap.CopyPixels(pixels, bitmapWidth * 4, 0);
    }

    // Measure how far the edges actually travel. Equal increments of the funnel
    // parameter otherwise move the wide middle far faster than either end.
    void MeasurePath() {
        var previous = new Point3D[vertices.Length];
        for (int i = 0; i < arcLengths.Length; ++i) {
            Shape((double)i / (arcLengths.Length - 1));
            if (i > 0) {
                double sum = 0;
                for (int j = 0; j < vertices.Length; ++j)
                    sum += (vertices[j] - previous[j]).LengthSquared;
                arcLengths[i] = arcLengths[i-1] + Math.Sqrt(sum / vertices.Length);
            }
            vertices.CopyTo(previous, 0);
        }
    }

    double PositionAt(double time) {
        return startContraction + ((motionClosing ? 1 : 0) - startContraction)
            * (.55 * time + .45 * Smooth(0, 1, time));
    }

    double FunnelAt(double distance) {
        double goal = arcLengths[arcLengths.Length-1] * distance;
        int i = 1;
        while (i < arcLengths.Length-1 && arcLengths[i] < goal) ++i;
        return (i-1 + (goal-arcLengths[i-1]) / (arcLengths[i]-arcLengths[i-1])) / (arcLengths.Length-1);
    }

    void BuildGenieFrames() {
        int index = 0;
        for (int i = 0; i < SampleCount; ++i) {
            double distance = PositionAt((double)i / (SampleCount-1));
            double p = FunnelAt(distance);
            opacity[i] = (float)(1 - Smooth(.8, 1, p));
            Shape(p);
            for (int j = 0; j <= StripCount; ++j) {
                edges[index++] = (float)(vertices[2*j].X * dpiScale);
                edges[index++] = (float)(vertices[2*j+1].X * dpiScale);
                edges[index++] = (float)(-vertices[2*j].Y * dpiScale);
            }
        }
    }

    bool TryCompose(bool reverse) {
        if (unavailable) return false;
        try {
            if (!reverse) CaptureNote();
            if (bitmapWidth <= 0 || bitmapHeight < StripCount) return false;
            if (zooming) BuildZoomFrames();
            else BuildGenieFrames();
            int result = PlayGenie(new WindowInteropHelper(window).Handle,
                reverse ? null : pixels, bitmapWidth, bitmapHeight, edges,
                zooming ? 1 : StripCount, SampleCount, opacity, durationMs / 1000);
            if (result >= 0) {
                compositorCreated = composing = animating = true;
                surface.Opacity = 0;
                genieClock.Restart();
                finishTimer.Interval = TimeSpan.FromMilliseconds(durationMs);
                finishTimer.Start();
                return true;
            }
            Debug.WriteLine("DirectComposition unavailable: " + result.ToString("X"));
        } catch (DllNotFoundException) { unavailable = true; }
          catch (EntryPointNotFoundException) { unavailable = true; }
          catch (BadImageFormatException) { unavailable = true; }
          catch (InvalidOperationException) { return false; }
          catch (COMException) { return false; }
        return false;
    }

    void DisposeAnimation() {
        RemoveSheet();
        if (compositorCreated) StopGenie(true);
    }

    void EndComposition(object sender, EventArgs args) {
        finishTimer.Stop();
        if (!motionClosing && surface.Opacity == 0) {
            // Keep the final compositor frame over the editor while the layered
            // WPF window repaints. A render-priority timer alone can run first.
            surface.Opacity = 1;
            CompositionTarget.Rendering += EditorRendered;
            // Also release the overlay if rendering is suspended during a session switch.
            finishTimer.Interval = TimeSpan.FromMilliseconds(180);
            finishTimer.Start();
            return;
        }
        FinishGenie();
    }

    int handoffFrames;
    void EditorRendered(object sender, EventArgs args) {
        if (++handoffFrames < 3) return;
        FinishGenie();
    }

    void CancelHandoff() {
        CompositionTarget.Rendering -= EditorRendered;
        handoffFrames = 0;
    }

    void AnimateWindow(bool opening, Forms.Screen monitor) {
        CancelHandoff();
        InterruptZoom();
        bool reversing = genieClock.IsRunning;
        if (reversing && composing)
            contraction = PositionAt(Math.Min(1, genieClock.Elapsed.TotalMilliseconds / durationMs));
        genieMonitor = monitor;
        motionClosing = !opening;
        if (!SystemParameters.ClientAreaAnimation || (RenderCapability.Tier >> 16) == 0) {
            FinishGenie();
            return;
        }
        if (!reversing) {
            sourceBounds = opening
                ? new Rect(restX + surface.Margin.Left, restY + surface.Margin.Top, surface.Width, surface.Height)
                : new Rect(travel.X + surface.Margin.Left, travel.Y + surface.Margin.Top,
                           surface.Width * scale.ScaleX, surface.Height * scale.ScaleY);
            StopZoom();
            SetPose(1, 1, restX, restY);
            contraction = opening ? 1 : 0;
            MeasurePath();
        }
        animating = true;
        startContraction = contraction;
        durationMs = FullDuration * (opening ? contraction : 1 - contraction);
        if (durationMs < 8) { FinishGenie(); return; }
        finishTimer.Stop();
        if ((!reversing || composing) && TryCompose(reversing)) return;

        // Fall back to the WPF mesh if the compositor or device is unavailable.
        if (composing) { StopGenie(true); composing = false; }
        if (viewport == null) CreateSheet();
        viewport.Width = Math.Ceiling(sourceBounds.Right);
        viewport.Height = Math.Ceiling(sourceBounds.Bottom);
        paper.BitmapCache = (BitmapCache)surface.CacheMode;
        paper.Target = Part<Grid>("noteSurface");
        surface.Opacity = 0;
        viewport.Visibility = Visibility.Visible;
        CompositionTarget.Rendering -= RenderGenie;
        CompositionTarget.Rendering += RenderGenie;
        elapsedMs = 0;
        DrawSheet(contraction);
        genieClock.Restart();
    }

    void RenderGenie(object sender, EventArgs args) {
        if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return;
        var camera = viewport.Camera as OrthographicCamera;
        double width = viewport.ActualWidth, height = viewport.ActualHeight;
        if (camera == null || camera.Width != width || camera.Position.Y != -height / 2)
            viewport.Camera = new OrthographicCamera(new Point3D(width / 2, -height / 2, 1),
                new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), width);
        // Limit the jump through the narrowest part of the funnel when a frame arrives late.
        elapsedMs += Math.Min(25, genieClock.Elapsed.TotalMilliseconds);
        genieClock.Restart();
        if (elapsedMs >= durationMs) {
            FinishGenie();
            return;
        }
        DrawSheet(PositionAt(elapsedMs / durationMs));
    }

    void RemoveSheet() {
        CancelHandoff();
        CompositionTarget.Rendering -= RenderGenie;
        finishTimer.Stop();
        if (composing) { StopGenie(false); composing = false; }
        genieClock.Reset();
        if (viewport != null) {
            viewport.Visibility = Visibility.Collapsed;
            paper.Target = null;
        }
        surface.Opacity = 1;
        zooming = animating = motionClosing = false;
    }

    void FinishGenie() {
        bool hide = motionClosing && Flush();
        RemoveSheet();
        if (hide) {
            window.Hide();
            if (expanded) ResetExpandedWindow(genieMonitor);
        } else SetPose(1, 1, restX, restY);
    }
}


