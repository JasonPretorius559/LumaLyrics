using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Luma;

/// <summary>Curves shared by the lyrics and the window. Ages are in seconds, so every frame is a pure function of song time.</summary>
static class Ease
{
    public static double Clamp(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;
    public static double Out(double t) => 1 - Math.Pow(1 - Clamp(t), 4);
    public static double InOut(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }
    /// <summary>0 to 1 with a small overshoot, settling in roughly 0.4 s.</summary>
    public static double Spring(double age, double speed = 17, double damping = .58)
    {
        if (age <= 0) return 0;
        if (age * speed * damping > 12) return 1;
        double w = speed * Math.Sqrt(1 - damping * damping);
        return 1 - Math.Exp(-damping * speed * age) * (Math.Cos(w * age) + damping * speed / w * Math.Sin(w * age));
    }
    /// <summary>Remaining distance after a step, 1 to 0. Summing it over recent steps stays continuous when they overlap.</summary>
    public static double Settle(double age, double speed = 10) => age <= 0 ? 1 : (1 + speed * age) * Math.Exp(-speed * age);
    public static Color Mix(Color a, Color b, double t)
    {
        t = Clamp(t);
        return Color.FromArgb(255, (byte)Lerp(a.R, b.R, t), (byte)Lerp(a.G, b.G, t), (byte)Lerp(a.B, b.B, t));
    }
}

/// <summary>A word as vector outlines on a 100-unit em, with its baseline at zero. Outlines scale without the glyph snapping of hinted text.</summary>
sealed class Shape
{
    /// <summary>Inter travels inside the app, with Windows fonts for scripts it does not cover.</summary>
    public static readonly FontFamily Sans = new(new Uri("pack://application:,,,/"), "./fonts/#Inter, Segoe UI Variable Display, Segoe UI");
    /// <summary>The painted and bladed faces that travel inside the app, each with Inter for letters it lacks.</summary>
    static readonly Dictionary<string, FontFamily> own = new()
    {
        ["Inter"] = Sans, ["Blade"] = Inside("New Rocker"), ["Spray"] = Inside("Sedgwick Ave Display"), ["Brush"] = Inside("Protest Revolution"), ["Drip"] = Inside("Rubik Wet Paint"), ["Abril"] = Inside("Abril Fatface"), ["Audio"] = Inside("Audiowide"), ["Comic"] = Inside("Bangers"),
        ["Stencil"] = Inside("Black Ops One"), ["Bungee"] = Inside("Bungee"), ["Creepster"] = Inside("Creepster"), ["Typewriter"] = Inside("Cutive Mono"), ["Jacquard"] = Inside("Jacquard 24"), ["Knewave"] = Inside("Knewave"), ["Chunky"] = Inside("Lilita One"), ["Limelight"] = Inside("Limelight"),
        ["Metal"] = Inside("Metal Mania"), ["Script"] = Inside("Pacifico"), ["Pirata"] = Inside("Pirata One"), ["Pixel"] = Inside("Press Start 2P"), ["Righteous"] = Inside("Righteous"), ["Glitch"] = Inside("Rubik Glitch"), ["Western"] = Inside("Rye"), ["Shrikhand"] = Inside("Shrikhand"), ["Terminal"] = Inside("VT323")
    };
    static FontFamily Inside(string name) => new(new Uri("pack://application:,,,/"), $"./fonts/#{name}, ./fonts/#Inter, Segoe UI");
    public static IEnumerable<string> Own => own.Keys;
    /// <summary>One weight only: asking for bold would have Windows thicken it and spoil the edges.</summary>
    public static bool Painted(string name) => name != "Inter" && own.ContainsKey(name);
    static readonly Dictionary<string, double> fits = new();
    /// <summary>How much larger or smaller a face should be set to take the room Inter takes.</summary>
    public static double Fit(string name)
    {
        if (!Painted(name)) return 1; if (fits.TryGetValue(name, out var held)) return held; const string text = "Keep the music close";
        return fits[name] = Math.Clamp(Of(text, new Typeface(Sans, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal)).Width / Of(text, new Typeface(Named(name), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)).Width, .56, 1.24);
    }
    public static FontFamily Named(string name) => own.TryGetValue(name, out var f) ? f : new FontFamily(name + ", Segoe UI");
    static readonly Dictionary<(string, Typeface), Shape> cache = new();
    public required Geometry Outline;
    public required (Geometry Outline, double X, double Width)[] Letters;
    public double Width;
    Rect? bounds;
    /// <summary>Measured once. A brush stroke has thousands of points to go over.</summary>
    public Rect Bounds => bounds ??= Outline.Bounds;
    Point[][]? loops;
    Point[]? dots;

    public static Shape Of(string text, Typeface face)
    {
        if (cache.TryGetValue((text, face), out var found)) return found;
        if (cache.Count > 1500) cache.Clear();
        FormattedText Lay(string s) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 100, Brushes.White, 1);
        // Joined and complex scripts must be shaped as whole words. Only simple alphabets are split and tracked.
        bool simple = text.All(c => c < 0x250 || c is >= '\u0370' and < '\u0530' and not (>= '\u0483' and <= '\u0489') || c is '’' or '‘' or '“' or '”' or '–' or '—' or '…');
        double track = simple && face.FontFamily.Source.Contains("#Inter") ? -2.8 : 0;
        double coarse = face.FontFamily.Source.Contains("#Protest") ? .32 : face.FontFamily.Source.Contains("#Rubik") || face.FontFamily.Source.Contains("#Metal") || face.FontFamily.Source.Contains("#Rye") || face.FontFamily.Source.Contains("#Shrik") ? .14 : 0;
        var parts = new List<(Geometry, double, double)>();
        var whole = new StreamGeometry { FillRule = FillRule.Nonzero }; var pen = whole.Open();
        double x = 0;
        void AddPart(string s, double at, double width)
        {
            var ft = Lay(s);
            var g = ft.BuildGeometry(new Point(0, -ft.Baseline)) ?? Geometry.Empty;
            g.Freeze(); if (coarse > 0) g = Thin(g, s, face, coarse);
            var one = new StreamGeometry { FillRule = FillRule.Nonzero }; using (var o = one.Open()) Trace(g, o, 0); one.Freeze(); parts.Add((one, at, width)); Trace(one, pen, at);
        }
        if (simple && text.Length > 1)
        {
            double before = 0;
            for (int i = 0; i < text.Length; i++)
            {
                // Differences between prefix widths keep the font's own kerning.
                double after = Lay(text[..(i + 1)]).WidthIncludingTrailingWhitespace;
                AddPart(text[i].ToString(), before + track * i, after - before);
                before = after;
            }
            x = before + track * (text.Length - 1);
        }
        else { x = Lay(text).WidthIncludingTrailingWhitespace; AddPart(text, 0, x); }
        pen.Close(); whole.Freeze();
        return cache[(text, face)] = new Shape { Outline = whole, Letters = parts.ToArray(), Width = x };
    }

    /// <summary>Copies an outline into one compact path. Windows unpacks any other kind of shape again each time it is measured or drawn.</summary>
    static void Trace(Geometry from, StreamGeometryContext to, double right)
    {
        var path = PathGeometry.CreateFromGeometry(from); var m = path.Transform?.Value ?? Matrix.Identity; m.Translate(right, 0);
        Point[] All(IEnumerable<Point> points) => points.Select(m.Transform).ToArray();
        foreach (var figure in path.Figures)
        {
            to.BeginFigure(m.Transform(figure.StartPoint), figure.IsFilled, figure.IsClosed);
            foreach (var part in figure.Segments)
                switch (part)
                {
                    case LineSegment x: to.LineTo(m.Transform(x.Point), x.IsStroked, x.IsSmoothJoin); break;
                    case PolyLineSegment x: to.PolyLineTo(All(x.Points), x.IsStroked, x.IsSmoothJoin); break;
                    case BezierSegment x: to.BezierTo(m.Transform(x.Point1), m.Transform(x.Point2), m.Transform(x.Point3), x.IsStroked, x.IsSmoothJoin); break;
                    case PolyBezierSegment x: to.PolyBezierTo(All(x.Points), x.IsStroked, x.IsSmoothJoin); break;
                    case QuadraticBezierSegment x: to.QuadraticBezierTo(m.Transform(x.Point1), m.Transform(x.Point2), x.IsStroked, x.IsSmoothJoin); break;
                    case PolyQuadraticBezierSegment x: to.PolyQuadraticBezierTo(All(x.Points), x.IsStroked, x.IsSmoothJoin); break;
                }
        }
    }

    static readonly Dictionary<(string, Typeface), Geometry> thinned = new();
    /// <summary>The painted faces trace every bristle. Windows works through each point again on every frame, so specks and wobbles too small to see are left out.</summary>
    static Geometry Thin(Geometry g, string text, Typeface face, double fine)
    {
        if (thinned.TryGetValue((text, face), out var held)) return held; if (thinned.Count > 600) thinned.Clear();
        var result = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var o = result.Open())
            foreach (var figure in g.GetFlattenedPathGeometry(.08, ToleranceType.Absolute).Figures)
            {
                var all = new List<Point> { figure.StartPoint }; foreach (var s in figure.Segments) if (s is LineSegment l) all.Add(l.Point); else if (s is PolyLineSegment p) all.AddRange(p.Points);
                if (all.Count < 3 || Math.Max(all.Max(p => p.X) - all.Min(p => p.X), all.Max(p => p.Y) - all.Min(p => p.Y)) < fine * 8) continue;
                // Keep the ends of each stretch and whatever stands out furthest between them.
                var keep = new bool[all.Count]; int far = 0; for (int i = 1; i < all.Count; i++) if ((all[i] - all[0]).LengthSquared > (all[far] - all[0]).LengthSquared) far = i;
                keep[0] = keep[far] = keep[^1] = true; var work = new Stack<(int, int)>(); work.Push((0, far)); work.Push((far, all.Count - 1));
                while (work.Count > 0)
                {
                    var (a, b) = work.Pop(); if (b - a < 2) continue; var v = all[b] - all[a]; double long2 = v.LengthSquared, worst = fine * fine; int at = -1;
                    for (int i = a + 1; i < b; i++) { var to = all[i] - all[a]; double off = long2 < 1e-9 ? to.LengthSquared : (to - v * Ease.Clamp(Vector.Multiply(to, v) / long2)).LengthSquared; if (off > worst) { worst = off; at = i; } }
                    if (at > 0) { keep[at] = true; work.Push((a, at)); work.Push((at, b)); }
                }
                o.BeginFigure(all[0], true, true); o.PolyLineTo(all.Where((_, i) => i > 0 && keep[i]).ToArray(), true, true);
            }
        result.Freeze(); return thinned[(text, face)] = result;
    }

    Point[][] Loops() => loops ??= Outlines(.12);
    Point[][] Outlines(double fine)
    {
        var all = new List<Point[]>();
        foreach (var figure in Outline.GetFlattenedPathGeometry(fine, ToleranceType.Absolute).Figures)
        {
            var points = new List<Point> { figure.StartPoint };
            void To(Point p)
            {
                points.Add(p);
            }
            foreach (var segment in figure.Segments)
            {
                if (segment is LineSegment line) To(line.Point);
                else if (segment is PolyLineSegment poly) foreach (var p in poly.Points) To(p);
            }
            To(figure.StartPoint);
            all.Add(points.ToArray());
        }
        return all.ToArray();
    }
    /// <summary>The word with every point of its outline moved, for the lens.</summary>
    public Geometry Bend(Matrix place, Func<Point, Point> lens)
    {
        var result = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var pen = result.Open())
            foreach (var loop in Loops())
            {
                if (loop.Length < 2) continue; pen.BeginFigure(lens(place.Transform(loop[0])), true, true);
                pen.PolyLineTo(loop.Skip(1).Select(p => lens(place.Transform(p))).ToArray(), false, false);
            }
        result.Freeze(); return result;
    }
    /// <summary>Points spread evenly through the inside of the word, for the particle styles.</summary>
    public Point[] Dots()
    {
        if (dots != null) return dots;
        var b = Bounds; if (b.IsEmpty) return dots = [];
        double step = Math.Max(4.3, Math.Sqrt(b.Width * b.Height / 1900));
        var rough = Outlines(.9); var found = new List<Point>(); var hits = new List<(double X, int Turn)>(); int row = 0;
        // One pass per row over the edges it crosses. Hit-testing every point would drop frames as a word arrives.
        for (double y = b.Top + step / 2; y < b.Bottom; y += step, row++)
        {
            hits.Clear();
            foreach (var loop in rough)
                for (int i = 1; i < loop.Length; i++)
                    if (loop[i - 1].Y <= y != loop[i].Y <= y)
                        hits.Add((loop[i - 1].X + (y - loop[i - 1].Y) / (loop[i].Y - loop[i - 1].Y) * (loop[i].X - loop[i - 1].X), loop[i].Y > loop[i - 1].Y ? 1 : -1));
            hits.Sort((p, q) => p.X.CompareTo(q.X));
            int next = 0, wind = 0;
            for (double x = b.Left + step * (row % 2 == 0 ? .5 : 1); x < b.Right; x += step)
            {
                while (next < hits.Count && hits[next].X <= x) wind += hits[next++].Turn;
                if (wind != 0) found.Add(new(x, y));
            }
        }
        return dots = found.ToArray();
    }
}

/// <summary>Passes drawing on to WPF and keeps a fingerprint of it, so a frame that looks the same as the last one is never sent to the graphics card.</summary>
sealed class Layer(DrawingContext dc, LyricView view)
{
    public void Close() => dc.Close();
    void Note(double x) => view.Note((long)Math.Round(x * 32));
    void Note(Rect r) { Note(r.X); Note(r.Y); Note(r.Width); Note(r.Height); }
    void Note(Point p) { Note(p.X); Note(p.Y); }
    static long Same(object? x) => x == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x);
    static long Code(Color c) => (long)c.A << 24 | (long)c.R << 16 | (long)c.G << 8 | c.B;
    void Note(Brush? b)
    {
        if (b is SolidColorBrush s) { view.Note(Code(s.Color)); return; }
        if (b is not GradientBrush g) { view.Note(Same(b)); return; }
        foreach (var stop in g.GradientStops) { view.Note(Code(stop.Color)); view.Note((long)(stop.Offset * 4096)); }
        void At(Point p) { view.Note((long)(p.X * 4096)); view.Note((long)(p.Y * 4096)); }
        if (g is LinearGradientBrush l) { At(l.StartPoint); At(l.EndPoint); } else if (g is RadialGradientBrush r) { At(r.Center); At(r.GradientOrigin); }
    }
    void Note(Pen? p) { if (p == null) { view.Note(1); return; } Note(p.Brush); Note(p.Thickness * 8); }
    void Note(Geometry g) { if (g is RectangleGeometry r) { Note(r.Rect); Note(r.RadiusX); } else view.Note(Same(g)); }
    public void PushTransform(MatrixTransform t)
    {
        if (!t.IsFrozen) t.Freeze(); var m = t.Matrix; view.Note(2);
        view.Note((long)Math.Round(m.M11 * 32768)); view.Note((long)Math.Round(m.M12 * 32768)); view.Note((long)Math.Round(m.M21 * 32768)); view.Note((long)Math.Round(m.M22 * 32768)); Note(m.OffsetX); Note(m.OffsetY); dc.PushTransform(t);
    }
    public void PushOpacity(double x) { view.Note(3); view.Note((long)(x * 255)); dc.PushOpacity(x); }
    public void PushClip(Geometry g) { if (g.CanFreeze) g.Freeze(); view.Note(4); Note(g); view.Keep(g); dc.PushClip(g); }
    public void Pop() { view.Note(5); dc.Pop(); }
    public void DrawGeometry(Brush? b, Pen? p, Geometry g) { if (g.CanFreeze) g.Freeze(); view.Note(6); Note(b); Note(p); Note(g); view.Keep(g); dc.DrawGeometry(b, p, g); }
    public void DrawEllipse(Brush? b, Pen? p, Point c, double x, double y) { view.Note(7); Note(b); Note(p); Note(c); Note(x); Note(y); dc.DrawEllipse(b, p, c, x, y); }
    public void DrawRectangle(Brush? b, Pen? p, Rect r) { view.Note(8); Note(b); Note(p); Note(r); dc.DrawRectangle(b, p, r); }
    public void DrawRoundedRectangle(Brush? b, Pen? p, Rect r, double x, double y) { view.Note(9); Note(b); Note(p); Note(r); Note(x); dc.DrawRoundedRectangle(b, p, r, x, y); }
    public void DrawLine(Pen p, Point a, Point b) { view.Note(10); Note(p); Note(a); Note(b); dc.DrawLine(p, a, b); }
    public void DrawImage(ImageSource i, Rect r) { view.Note(11); view.Note(Same(i)); Note(r); dc.DrawImage(i, r); }
    /// <summary>For pictures that are painted over in place.</summary>
    public void DrawLiving(ImageSource i, Rect r) { view.Fresh = true; dc.DrawImage(i, r); }
}

public class LyricView : FrameworkElement
{
    internal Player? Host;
    internal bool Sample, Overlay, Live, Wall;
    internal string? Tile, Skin;
    /// <summary>For words on the shared sheet: the places in other windows where they are seen.</summary>
    internal LyricView[]? Stands;
    readonly DrawingVisual[] under = [new(), new()]; readonly object?[] figures = new object?[2]; readonly bool[] shownNow = new bool[2];
    readonly DrawingVisual main = new(); readonly DrawingVisual[] soft = new DrawingVisual[7];
    int used, dirty;
    internal DotField? Dots;
    /// <summary>Set when a frame must be shown whatever its fingerprint says.</summary>
    internal bool Fresh;
    internal static int Drawn; internal static Exception? Fault;
    long mark, shown; int still;
    internal void Note(long x) => mark = (long)System.Numerics.BitOperations.RotateLeft((ulong)(mark ^ x) * 0x9E3779B97F4A7C15, 29);
    public LyricView()
    {
        AddVisualChild(vault); foreach (var x in under) AddVisualChild(x); AddVisualChild(main); for (int i = 0; i < soft.Length; i++) AddVisualChild(soft[i] = new DrawingVisual());
    }
    protected override int VisualChildrenCount => soft.Length + 4;
    protected override Visual GetVisualChild(int index) => index == 0 ? vault : index < 3 ? under[index - 1] : index == 3 ? main : soft[index - 4];
    /// <summary>The whole area takes the pointer. Painting something invisible for that would have Windows compose all of it again on every frame.</summary>
    protected override HitTestResult HitTestCore(PointHitTestParameters at) => new PointHitTestResult(this, at.HitPoint);
    /// <summary>Linework behind the words. It is drawn once for as long as its key stays the same, kept as a picture, and then only moved and faded.</summary>
    internal void Under(object key, Matrix place, double opacity, Action<DrawingContext> draw)
    {
        int n = Array.FindIndex(figures, x => key.Equals(x)); if (n < 0) n = shownNow[0] ? 1 : 0; shownNow[n] = true; var v = under[n];
        if (!key.Equals(figures[n]))
        {
            figures[n] = key; v.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX); using var dc = v.RenderOpen(); draw(dc);
        }
        place = new(Math.Round(place.M11, 4), 0, 0, Math.Round(place.M22, 4), Math.Round(place.OffsetX, 2), Math.Round(place.OffsetY, 2)); opacity = Math.Round(opacity, 3);
        if (v.Transform?.Value != place) v.Transform = new MatrixTransform(place); if (v.Opacity != opacity) v.Opacity = opacity;
        Note(key.GetHashCode()); Note((long)(place.M11 * 32768)); Note((long)(place.M22 * 32768)); Note((long)(opacity * 1000));
    }
    readonly ContainerVisual vault = new() { Opacity = 0 }; readonly Dictionary<Geometry, int> outlines = new(); readonly List<Geometry> steady = new(); int frame, stored;
    /// <summary>
    /// WPF lets go of a frame before it takes the next one, and with it of every outline in it, so each letter would be sent to the
    /// renderer again on every frame. An outline that comes back is held by a drawing nobody sees, and is sent once.
    /// </summary>
    internal void Keep(Geometry g)
    {
        if (Tile != null || !g.IsFrozen || g is RectangleGeometry or EllipseGeometry or LineGeometry) return;
        // Minus one marks what is held already. A shape made for one frame only is never held.
        if (!outlines.TryGetValue(g, out int last)) outlines[g] = frame; else if (last >= 0 && last == frame - 1) { outlines[g] = -1; steady.Add(g); } else if (last >= 0) outlines[g] = frame;
    }
    void Store()
    {
        if (steady.Count > 0)
        {
            var held = new DrawingVisual(); using (var dc = held.RenderOpen()) foreach (var x in steady) dc.DrawGeometry(Brushes.Black, null, x);
            vault.Children.Add(held); stored += steady.Count; steady.Clear();
        }
        if (++frame % 300 != 0) return;
        if (stored > 500) { vault.Children.Clear(); outlines.Clear(); stored = 0; }
        else foreach (var x in outlines.Where(x => x.Value >= 0 && x.Value < frame - 2).Select(x => x.Key).ToArray()) outlines.Remove(x);
    }
    readonly (int Radius, Layer Context)[] open = new (int, Layer)[7];
    /// <summary>A layer with a real blur, or null once this frame's few layers are taken. Words with much the same blur share one, which spares the graphics card.</summary>
    internal Layer? Soft(double radius)
    {
        int key = Math.Clamp((int)Math.Round(radius), 1, 18); // wider blurs look much the same and cost far more
        for (int i = 0; i < used; i++) if (open[i].Radius == key) { Note(20 + i); return open[i].Context; }
        if (used == soft.Length) return null;
        var v = soft[used]; Note(40 + key);
        if (v.Effect is not BlurEffect blur) v.Effect = new BlurEffect { RenderingBias = RenderingBias.Performance, Radius = key };
        else if (blur.Radius != key) blur.Radius = key;
        open[used] = (key, new Layer(v.RenderOpen(), this)); return open[used++].Context;
    }
    protected override void OnRender(DrawingContext dc) { base.OnRender(dc); Redraw(); }
    /// <summary>Draws the current moment. When nothing has changed since the last frame, that frame simply stays.</summary>
    internal void Redraw()
    {
        used = 0; mark = 17; Array.Clear(shownNow); Note((long)(ActualWidth * 8)); Note((long)(ActualHeight * 8)); var dc = new Layer(main.RenderOpen(), this);
        // One line that can't be drawn must never take the whole app down. The last good frame stays up instead.
        try { if (ActualWidth > 10 && ActualHeight > 10) Host?.Paint(this, dc); }
        catch (Exception e) { Fault = e; Player.Report(e); return; }
        for (int i = 0; i < under.Length; i++) if (!shownNow[i] && figures[i] != null) { figures[i] = null; under[i].CacheMode = null; using (under[i].RenderOpen()) { } }
        // A drawing only replaces the one on screen once it is closed.
        // Skipping single frames would break the even beat of a movement that is just coming to rest, so it has to be still for a moment first.
        still = mark == shown && !Fresh ? still + 1 : 0; if (still > 12) return;
        shown = mark; Fresh = false; Drawn++; Store(); dc.Close();
        for (int i = 0; i < used; i++) open[i].Context.Close();
        for (int i = used; i < dirty; i++) { using (soft[i].RenderOpen()) { } soft[i].Effect = null; }
        dirty = used;
    }
}

/// <summary>Particles painted into one image per frame. A thousand separate drawings cost the graphics card far more than one small upload.</summary>
sealed class DotField
{
    WriteableBitmap? image; int[] pixels = []; int width, height; double scale;
    Int32Rect painted, last;
    public bool Any;
    public void Begin(double w, double h, double dpi)
    {
        int pw = (int)Math.Ceiling(w * dpi), ph = (int)Math.Ceiling(h * dpi); scale = dpi; Any = true;
        if (image == null || pw != width || ph != height)
        {
            width = pw; height = ph; pixels = new int[pw * ph]; image = new WriteableBitmap(pw, ph, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32, null); last = painted = Int32Rect.Empty;
        }
        for (int y = painted.Y; y < painted.Y + painted.Height; y++) Array.Clear(pixels, y * width + painted.X, painted.Width);
        last = painted; painted = Int32Rect.Empty;
    }
    public void Dot(double x, double y, double r, Color c, double alpha)
    {
        if (alpha < .01) return;
        x *= scale; y *= scale; r *= scale;
        int left = Math.Max(0, (int)(x - r - .5)), right = Math.Min(width - 1, (int)(x + r + .5)), top = Math.Max(0, (int)(y - r - .5)), bottom = Math.Min(height - 1, (int)(y + r + .5));
        if (left > right || top > bottom) return;
        double inner = Math.Max(0, r - .5) * Math.Max(0, r - .5), outer = (r + .5) * (r + .5);
        for (int py = top; py <= bottom; py++)
            for (int px = left; px <= right; px++)
            {
                double dx = px + .5 - x, dy = py + .5 - y, d = dx * dx + dy * dy; if (d >= outer) continue;
                double a = alpha * (d <= inner ? 1 : Math.Min(1, r + .5 - Math.Sqrt(d))), keep = 1 - a; ref int p = ref pixels[py * width + px];
                p = (int)(255 * a + ((p >> 24) & 255) * keep + .5) << 24 | (int)(c.R * a + ((p >> 16) & 255) * keep + .5) << 16 | (int)(c.G * a + ((p >> 8) & 255) * keep + .5) << 8 | (int)(c.B * a + (p & 255) * keep + .5);
            }
        painted = Join(painted, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
    }
    static Int32Rect Join(Int32Rect a, Int32Rect b)
    {
        if (a.IsEmpty) return b; if (b.IsEmpty) return a;
        int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y); return new(x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
    }
    public void Draw(Layer dc)
    {
        var area = Join(painted, last); if (area.IsEmpty) return;
        image!.WritePixels(area, pixels, width * 4, area.Y * width + area.X);
        dc.DrawLiving(image, new Rect(0, 0, width / scale, height / scale));
    }
}

/// <summary>Small helpers for the window's own transitions.</summary>
static class Glide
{
    static readonly IEasingFunction ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction Pop = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .35 };
    public static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(Glide),
        new PropertyMetadata(0d, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));
    public static bool On = true;
    public static void To(this IAnimatable target, DependencyProperty property, double value, double seconds = .35, double? from = null, IEasingFunction? curve = null, Action? done = null)
    {
        if (!On || !SystemParameters.ClientAreaAnimation) seconds = 0;
        if (seconds == 0)
        {
            target.BeginAnimation(property, null); ((DependencyObject)target).SetValue(property, value); done?.Invoke(); return;
        }
        var a = new DoubleAnimation(value, TimeSpan.FromSeconds(seconds)) { EasingFunction = curve ?? ease, From = from };
        if (done != null) a.Completed += (_, _) => done();
        target.BeginAnimation(property, a);
    }
    public static void Smooth(ScrollViewer view)
    {
        double goal = 0; bool moving = false;
        view.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            goal = Math.Clamp((moving ? goal : view.VerticalOffset) - e.Delta * .9, 0, view.ScrollableHeight);
            moving = true; double mine = goal;
            view.To(OffsetProperty, goal, .45, view.VerticalOffset, null, () => { if (mine == goal) moving = false; });
        };
    }
}
