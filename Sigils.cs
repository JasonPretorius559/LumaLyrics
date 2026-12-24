using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Luma;

/// <summary>Mirrored, thorned linework. Every number gives its own figure, drawn once and kept.</summary>
static class Sigils
{
    static readonly Dictionary<(int, bool), Shape> made = new();
    /// <summary>A figure about 200 units wide around zero, or a tall one of about the same size.</summary>
    public static Shape Of(int seed, bool tall = false)
    {
        if (made.TryGetValue((seed, tall), out var held)) return held;
        if (made.Count > 60) made.Clear();
        var random = new Random(seed * 7919 + (tall ? 5 : 1)); double R(double a, double b) => a + (b - a) * random.NextDouble();
        var g = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var o = g.Open())
        {
            // A blade is two curves that meet in a point at both ends.
            void Blade(Point a, Point b, double bend, double thick)
            {
                foreach (int side in new[] { 1, -1 })
                {
                    Point P(Point p) => tall ? new(p.Y * side, p.X - 50) : new(p.X * side, p.Y); Vector v = b - a; var n = new Vector(-v.Y, v.X) / Math.Max(1, v.Length); var mid = a + v * .42;
                    o.BeginFigure(P(a), true, true); o.QuadraticBezierTo(P(mid + n * (bend + thick)), P(b), false, true); o.QuadraticBezierTo(P(mid + n * (bend - thick)), P(a), false, true);
                }
            }
            double lean = R(-7, 7); Blade(new(-3, 0), new(100, lean), R(-9, 9), R(2.2, 3.4)); Blade(new(14, 0), new(R(70, 88), -lean * 1.6), R(-12, 12), 1.5);
            for (int i = 0; i < 5; i++) { double x = R(6, 60); foreach (int up in new[] { -1, 1 }) Blade(new(x, 0), new(x + R(16, 42), up * R(5, 22)), up * R(-3, 0), R(.7, 1.3)); }
            int hooks = random.Next(4, 7);
            for (int i = 0; i < hooks; i++)
            {
                double x = 4 + i * 74.0 / hooks + R(-3, 3), reach = R(18, 40) * (1 - i * .09), sweep = R(8, 30);
                foreach (int up in new[] { -1, 1 })
                {
                    var from = new Point(x, 0); var tip = new Point(x + sweep, up * reach); double bend = up * R(4, 11); Blade(from, tip, bend, R(1.3, 2.4));
                    // It carries on past the bend as a long needle, and carries thorns.
                    Blade(tip - new Vector(2, up * 2), new(tip.X + R(12, 34), tip.Y + up * R(5, 16)), up * R(-5, -1.5), R(.8, 1.4)); Blade(tip, new(tip.X - R(4, 9), tip.Y + up * R(6, 14)), up * R(-1.5, 1.5), R(.6, 1)); var on = from + (tip - from) * .55 + new Vector(-up * bend * .5, 0) * .4;
                    Blade(on, new(on.X + R(7, 15), on.Y + up * R(-8, 5)), R(-2, 2), R(.7, 1.3)); if (R(0, 1) > .4) Blade(on, new(on.X - R(5, 10), on.Y + up * R(3, 9)), R(-2, 2), R(.6, 1.1));
                }
            }
            Blade(new(0, -R(34, 46)), new(0, R(34, 46)), 0, R(2.4, 3.6)); foreach (int up in new[] { -1, 1 }) { Blade(new(1, up * 6), new(R(9, 20), up * R(34, 47)), up * R(-3, 2), 1.3); Blade(new(1, up * 20), new(R(8, 14), up * R(23, 30)), 0, .9); }
        }
        g.Freeze(); return made[(seed, tall)] = new Shape { Outline = g, Letters = [(g, 0, 0)], Width = 0 };
    }
    static readonly Dictionary<double, Brush> steels = new();
    /// <summary>A faint metal sheen for a figure behind the lyrics or on a card.</summary>
    public static Brush Steel(double strength)
    {
        if (steels.TryGetValue(strength, out var held)) return held;
        var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) }; foreach (var (a, at) in new[] { (1.0, 0.0), (.35, .42), (.9, .55), (.25, 1.0) }) fill.GradientStops.Add(new(Color.FromArgb((byte)(255 * strength * a), 214, 224, 236), at)); fill.Freeze(); return steels[strength] = fill;
    }
}

public partial class Player
{
    sealed partial class Score
    {
        static readonly Dictionary<(int, int), Brush> metals = new();
        /// <summary>Polished steel in any colour: a bright top, a dark horizon and a second light under it.</summary>
        Brush Chrome(Color c, double alpha)
        {
            c = Color.FromRgb((byte)(c.R & 0xF8), (byte)(c.G & 0xF8), (byte)(c.B & 0xF8)); int a = (int)(Ease.Clamp(alpha * fade) * 255); var key = (c.R << 16 | c.G << 8 | c.B, a); if (metals.TryGetValue(key, out var held)) return held;
            if (metals.Count > 400) metals.Clear(); var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.12, 1) };
            void Stop(Color to, double mix, double at) { var x = Ease.Mix(c, to, mix); x.A = (byte)a; b.GradientStops.Add(new(x, at)); }
            Stop(Colors.White, .85, 0); Stop(Colors.White, .1, .34); Stop(Colors.Black, .34, .53); Stop(Colors.White, .9, .58); Stop(Colors.Black, .1, .8); Stop(Colors.Black, .38, 1); b.Freeze(); return metals[key] = b;
        }
        Brush Finish(Color c, double alpha, double size) => metal && alpha * fade > .5 && size > 20 && Light(c) > .4 ? Chrome(c, alpha) : kind.Finish == "Fade" && size > 20 ? Fade(c, alpha) : Ink(c, alpha);
        static readonly Dictionary<(Color, Color), Brush> fades = new();
        /// <summary>From the colour of the word down into the glow of the theme.</summary>
        Brush Fade(Color c, double alpha)
        {
            c.A = (byte)(Ease.Clamp(alpha * fade) * 255); if (fades.TryGetValue((c, second), out var held)) return held; if (fades.Count > 400) fades.Clear();
            var low = Ease.Mix(c, second, .75); low.A = c.A; var b = new LinearGradientBrush(c, low, 90); b.GradientStops[0].Offset = .25; b.Freeze(); return fades[(c, second)] = b;
        }

        static Brush Solid(Color c, double alpha) { c.A = (byte)(alpha * 255); var b = new SolidColorBrush(c); b.Freeze(); return b; }

        // ---- fisheye -------------------------------------------------------------------------------------------
        static readonly Dictionary<(Shape, Matrix, (double, double, double, double)), Geometry> bends = new();
        /// <summary>Bending is the same work until the word moves, so the words at rest are kept.</summary>
        static Geometry Bent(Shape s, Matrix m, Func<Point, Point> lens, (double, double, double, double) glass)
        {
            m = new(Math.Round(m.M11, 4), 0, 0, Math.Round(m.M22, 4), Math.Round(m.OffsetX, 1), Math.Round(m.OffsetY, 1));
            if (bends.TryGetValue((s, m, glass), out var held)) return held;
            if (bends.Count > 80) bends.Clear(); return bends[(s, m, glass)] = s.Bend(m, lens);
        }
        static readonly Shape wires = Wires();
        /// <summary>A fine grid. Through the lens it bows out like the view from a door's peephole.</summary>
        static Shape Wires()
        {
            var g = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var o = g.Open())
            {
                void Strip(bool down, double at) { const int n = 40; Point P(double u, double v) => down ? new(v, u) : new(u, v); double from = -1.7, to = 1.7, t = .0035; o.BeginFigure(P(from, at - t), true, true); for (int i = 1; i <= n; i++) o.LineTo(P(from + (to - from) * i / n, at - t), false, false); for (int i = n; i >= 0; i--) o.LineTo(P(from + (to - from) * i / n, at + t), false, false); }
                for (int i = -6; i <= 6; i++) { Strip(true, i * .24); Strip(false, i * .24); }
            }
            g.Freeze(); return new Shape { Outline = g, Letters = [(g, 0, 0)], Width = 0 };
        }
        /// <summary>The whole stage is seen through a fisheye lens: the middle swells to almost twice its size, and everything near the edge is squeezed and bent around it.</summary>
        void Lens(Row r, int k, bool across)
        {
            double slide = 0; for (int d = 0; d > -5; d--) if (Near(r, k, d) is { } x) slide += 1 - Ease.Spring(Age(x.Row, x.Word), 15, .72);
            double rx = Math.Min(w * .5, h * (tile ? 1 : 1.25)), ry = h * .5, power = across ? 2.7 : 2.4, full = Math.Atan(power), size = h * (across ? .36 : .38);
            Point Glass(Point p)
            {
                double x = (p.X - cx) / rx, y = (p.Y - cy) / ry, d = Math.Sqrt(x * x + y * y); if (d < 1e-4) return p; double g = Math.Atan(power * d) / full / d; return new(cx + x * g * rx, cy + y * g * ry);
            }
            var glass = (rx, ry, w, h + (across ? .5 : 0));
            var grid = Matrix.Identity; grid.Scale(rx, ry); grid.Translate(cx, cy); var mark = Matrix.Identity; mark.Scale(rx * 1.25 / 100, ry * 1.5 / 50); mark.Translate(cx, cy);
            view.Under((style, r.Index, w, h, fg, hi), Matrix.Identity, fade, under =>
            {
                under.DrawGeometry(Solid(fg, tile ? .1 : .13), null, Bent(wires, grid, Glass, glass)); if (kind.Pattern == "Sigil") under.DrawGeometry(Solid(hi, .16), null, Bent(Sigils.Of(r.Index + 3), mark, Glass, glass));
            });
            var near = Enumerable.Range(-5, 10).Select(d => (D: d, At: Near(r, k, d))).Where(x => x.At != null).Select(x => { var s = Shape.Of(x.At!.Value.Row.Words[x.At.Value.Word].Text.Trim(), heavy); return (x.D, x.At.Value.Row, x.At.Value.Word, Shape: s, Size: Math.Min(size, rx * 1.3 / Math.Max(1, s.Width) * 100)); }).ToArray();
            var centres = new double[near.Length]; for (int n = 1; n < near.Length; n++) centres[n] = centres[n - 1] + (near[n - 1].Shape.Width * near[n - 1].Size + near[n].Shape.Width * near[n].Size) / 200 + size * .42;
            double pos = Math.Clamp(-slide - near[0].D, 0, near.Length - 1); int at = Math.Min((int)pos, Math.Max(0, near.Length - 2)); double camera = near.Length == 1 ? 0 : Ease.Lerp(centres[at], centres[at + 1], pos - at);
            foreach (int n in Enumerable.Range(0, near.Length).OrderByDescending(n => Math.Abs(near[n].D)))
            {
                var (d, row, j, shape, big) = near[n]; double rel = d + slide, far = Math.Abs(rel), alpha = Ease.Clamp(((across ? 4.2 : 2.6) - far) / .7) * Ease.Lerp(1, .55, Ease.Clamp(far)); if (alpha <= 0) continue;
                double a = Age(row, j), s = big * Ease.Lerp(1, across ? .9 : .7, Ease.Clamp(far)) / 100, x = across ? cx + centres[n] - camera : cx, y = across ? cy : cy + rel * h * .36; if (Math.Abs(x - cx) - shape.Width * s / 2 > w * 1.6) continue;
                var m = Matrix.Identity; m.Translate(-shape.Width / 2, 35); m.Scale(s, s); m.Translate(x, y); var bent = Bent(shape, m, Glass, glass); double lit = a < 0 ? 0 : Ease.Clamp(a / .12) * (1 - Ease.Clamp(far));
                if (lit > .3)
                {
                    // Red and cyan come apart as the word hits, like light through cheap glass.
                    double split = h * (.006 + .03 * Math.Exp(-7 * a)) * lit; foreach (var (c, way) in new[] { (Color.FromRgb(255, 30, 70), -1), (Color.FromRgb(40, 230, 255), 1) }) { Push(Move(split * way, split * .25 * way), .7); dc.DrawGeometry(Ink(c, 1), null, bent); Pop(); }
                }
                dc.DrawGeometry(Finish(prefs.Words ? Ease.Mix(fg, hi, lit) : fg, alpha, big), null, bent);
                if (d == 0) Icon(row.Words[j].Text, cx + rx * .7, cy - ry * .56, h * .2, a, 1 - Ease.Clamp(far * 1.6));
            }
        }

        // ---- sigil and tag -------------------------------------------------------------------------------------
        /// <summary>Chrome lettering with blades that grow out from behind it, a new figure for every line.</summary>
        void Sigil(Row r, bool leaving)
        {
            double a = leaving ? 99 : Age(r.Time) + .1, u = Ease.Out(a / .9), pulse = 0; for (int j = 0; j < r.Words.Length; j++) if (Age(r, j) is > 0 and < 1.5 and var x) pulse = Math.Max(pulse, Math.Exp(-5 * x));
            var b = Flow(r.Words, Math.Min(fs * 1.75, h * .32), w * .84, 2); double wide = Math.Min(w * .98, Math.Max(b.Width * 1.5, h * 1.5)), high = Math.Min(h * .98, wide * .62);
            if (u > 0)
            {
                var m = Matrix.Identity; m.Scale(.35 + .65 * u, .7 + .3 * u); m.Translate(cx, cy);
                // Lit fully in the picture, and brought up and down with the voice from outside.
                view.Under((style, r.Index, wide, high, hi), m, ((tile ? .42 : .36) + .4 * pulse) * u * fade, under =>
                {
                    var line = Sigils.Of(r.Index + 11).Outline; under.PushTransform(new ScaleTransform(wide / 200, high / 100)); foreach (var (thick, glow) in new[] { (4.5, .05), (2.6, .07), (1.2, .1) }) under.DrawGeometry(null, new Pen(Solid(hi, glow), thick), line);
                    under.DrawGeometry(Chrome(Ease.Mix(muted, hi, .5), 1 / Math.Max(.01, fade)), null, line); under.Pop();
                });
            }
            // A dark edge parts the lettering from the blades.
            foreach (var item in b.Items)
                if (Age(r, item.Word) is > 0 and var x)
                {
                    dc.PushTransform(new MatrixTransform(At(item.Shape, w * .08 + (w * .84 - b.Widths[item.Line]) / 2 + item.X, Baseline(b, item.Line, cy), b.Size))); var night = Light(fg) < .5 ? Colors.White : Color.FromRgb(3, 3, 4); double shut = Ease.Clamp((x - .05) / .25);
                    dc.DrawGeometry(null, Line(night, .3 * shut, 24), item.Shape.Outline); dc.DrawGeometry(null, Line(night, .85 * shut, 11), item.Shape.Outline); dc.Pop();
                }
            Text(r, b, w * .08, w * .84, .5, cy, Way.Arrive);
        }

        static readonly Dictionary<Shape, (Geometry Mist, Point[] Runs)> sprays = new();
        /// <summary>What a spray can leaves around a word: a ring of specks, and the places where paint gathers and runs.</summary>
        static (Geometry Mist, Point[] Runs) Spray(Shape s)
        {
            if (sprays.TryGetValue(s, out var held)) return held; if (sprays.Count > 200) sprays.Clear();
            var dots = s.Dots(); var mist = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var o = mist.Open())
                for (int n = 0; n < 46 && dots.Length > 0; n++)
                {
                    var p = dots[(int)(Seed(n + 1.3) * (dots.Length - 1))]; double turn = Seed(n + 9.1) * Math.Tau, far = 5 + 30 * Math.Pow(Seed(n + 4.4), 2), size = .5 + 1.5 * Math.Pow(Seed(n + 2.2), 3); p += new Vector(Math.Cos(turn), Math.Sin(turn)) * far;
                    o.BeginFigure(new(p.X - size, p.Y), true, true); o.ArcTo(new(p.X + size, p.Y), new(size, size), 0, false, SweepDirection.Clockwise, false, false); o.ArcTo(new(p.X - size, p.Y), new(size, size), 0, false, SweepDirection.Clockwise, false, false);
                }
            mist.Freeze(); var low = dots.GroupBy(p => (int)(p.X / 7)).Select(g => g.MaxBy(p => p.Y)).Where(p => p.Y > -12).ToArray();
            return sprays[s] = (mist, low.Where((_, n) => Seed(n * 3.1 + s.Width) > .74).Take(4).ToArray());
        }
        /// <summary>Every word is sprayed on a little crooked, throws specks around it and then starts to run.</summary>
        void Tag(Row r, bool leaving)
        {
            var b = Flow(r.Words, Math.Min(fs * 1.5, h * .3), w * .9, 2);
            foreach (var item in b.Items)
            {
                double a = leaving ? 99 : Age(r, item.Word); if (a <= 0) break; double seed = Seed(item.Word * 3.3 + r.Index * 1.7 + 1), u = Ease.Out(a / .22), k2 = b.Size / 100, wide = item.Shape.Width * k2, x = w * .05 + (w * .9 - b.Widths[item.Line]) * align + item.X, y = Baseline(b, item.Line, cy - h * .03) + (seed - .5) * b.Size * .16;
                var tilt = Matrix.Identity; tilt.RotateAt((seed - .5) * 9, x + wide / 2, y - b.Size * .3); double grow = Ease.Lerp(1.18, 1, u); tilt.ScaleAt(grow, grow, x + wide / 2, y - b.Size * .3); Push(tilt);
                Color c = prefs.Words ? Ease.Mix(hi, item.Word % 3 == 1 ? hi : fg, Ease.InOut((a - Length(r, item.Word)) / .5)) : fg; var (mist, runs) = Spray(item.Shape); var place2 = At(item.Shape, x, y, b.Size);
                Word(item.Shape, x, y, b.Size, c, .55 * u, 1.03, b.Size * .17); Put(mist, place2, Ink(c, .8 * u)); Word(item.Shape, x, y, b.Size, c, u);
                for (int n = 0; n < runs.Length; n++)
                {
                    double s2 = Seed(n * 5.7 + seed * 9), run = b.Size * (.16 + .62 * s2) * (animate ? Ease.Out((a - .15 - s2 * .3) / 2.6) : 1), thin = b.Size * (.022 + .016 * s2), px = x + runs[n].X * k2, py = y + runs[n].Y * k2; if (run <= .5) continue;
                    dc.DrawRoundedRectangle(Ink(c, .95), null, new Rect(px - thin / 2, py - thin, thin, run + thin), thin / 2, thin / 2); dc.DrawEllipse(Ink(c, .95), null, new(px, py + run - thin * .2), thin * .8, thin * 1.15);
                }
                Pop(); Icon(r.Words[item.Word].Text, x + wide, y - b.Size * .82, b.Size * .55, a - .1);
            }
        }
    }
}
