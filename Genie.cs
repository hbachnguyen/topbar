using System;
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

    // Solve the time component of cubic-bezier(.25,.1,.25,1) before evaluating distance.
    static double GenieEase(double time) {
        double u = time;
        for (int i = 0; i < 6; i++) {
            double error = .75 * u * (1 - u) + u * u * u - time;
            u -= error / (.75 - 1.5 * u + 3 * u * u);
        }
        return .3 * u * (1 - u) * (1 - u) + u * u * (3 - 2 * u);
    }

    void DrawSheet(double p) {
        contraction = p;
        double funnel = Smooth(0, .35, p);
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
        sheet.Positions = new Point3DCollection(vertices);
        viewport.Opacity = 1 - Smooth(.8, 1, p);
    }

    void AnimateWindow(bool opening, Forms.Screen monitor) {
        bool reversing = genieClock.IsRunning;
        genieMonitor = monitor;
        motionClosing = !opening;
        if (!SystemParameters.ClientAreaAnimation || (RenderCapability.Tier >> 16) == 0) {
            FinishGenie();
            return;
        }
        if (!reversing) {
            if (viewport == null) CreateSheet();
            sourceBounds = opening
                ? new Rect(restX + surface.Margin.Left, restY + surface.Margin.Top, surface.Width, surface.Height)
                : new Rect(travel.X + surface.Margin.Left, travel.Y + surface.Margin.Top,
                           surface.Width * scale.ScaleX, surface.Height * scale.ScaleY);
            viewport.Width = Math.Ceiling(sourceBounds.Right);
            viewport.Height = Math.Ceiling(sourceBounds.Bottom);
            StopZoom();
            SetPose(1, 1, restX, restY);
            paper.BitmapCache = (BitmapCache)surface.CacheMode;
            paper.Target = Part<Grid>("noteSurface");
            surface.Opacity = 0;
            viewport.Visibility = Visibility.Visible;
            contraction = opening ? 1 : 0;
            CompositionTarget.Rendering += RenderGenie;
        }
        animating = true;
        startContraction = contraction;
        durationMs = 330 * (opening ? contraction : 1 - contraction);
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
        double target = motionClosing ? 1 : 0;
        DrawSheet(startContraction + (target - startContraction) * GenieEase(elapsedMs / durationMs));
    }

    void RemoveSheet() {
        CompositionTarget.Rendering -= RenderGenie;
        genieClock.Reset();
        if (viewport != null) {
            viewport.Visibility = Visibility.Collapsed;
            paper.Target = null;
        }
        surface.Opacity = 1;
        animating = motionClosing = false;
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
