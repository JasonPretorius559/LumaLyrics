using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Luma;

/// <summary>The looks from version 1, drawn again to go with the rest.</summary>
public partial class Player
{
    sealed partial class Score
    {
        bool Marked(string word) => prefs.Emoji && Emoji.For(word) is var code and not 0 && Emoji.Picture(code) != null;
        /// <summary>Pops in the emoji for a word, centred on a point.</summary>
        void Icon(string word, double x, double y, double size, double age, double alpha = 1)
        {
            if (age <= 0 || !prefs.Emoji || Emoji.For(word) is not (var code and not 0) || Emoji.Picture(code) is not { } picture) return;
            double u = animate ? Ease.Spring(age, 15, .5) : 1, half = size / 2; var m = Matrix.Identity; m.Scale(.3 + .7 * u, .3 + .7 * u); m.Rotate((1 - u) * -30); m.Translate(x, y);
            dc.PushOpacity(Ease.Clamp(age / .1) * alpha * fade); dc.PushTransform(new MatrixTransform(m)); dc.DrawImage(picture, new Rect(-half, -half, size, size)); dc.Pop(); dc.Pop();
        }

        static readonly Dictionary<(double, double, double, double), Geometry> shines = new();
        static readonly Dictionary<(Shape, Matrix, (double, double, double, double)), Geometry> bends = new();
        /// <summary>Bending is the same work until the word moves, so the words at rest are kept.</summary>
        static Geometry Bent(Shape s, Matrix m, Func<Point, Point> lens, (double, double, double, double) glass)
        {
            m = new(Math.Round(m.M11, 4), 0, 0, Math.Round(m.M22, 4), Math.Round(m.OffsetX, 1), Math.Round(m.OffsetY, 1));
            if (bends.TryGetValue((s, m, glass), out var held)) return held;
            if (bends.Count > 60) bends.Clear(); return bends[(s, m, glass)] = s.Bend(m, lens);
        }
        /// <summary>Words pass behind a glass lens. Their outlines are bent point by point, so letters bulge towards the middle.</summary>
        void Lens(Row r, int k, bool across)
        {
            double slide = 0; for (int d = 0; d > -5; d--) if (Near(r, k, d) is { } x) slide += 1 - Ease.Spring(Age(x.Row, x.Word), 14, .76);
            double ry = h * (across ? .43 : .4), rx = Math.Min(w * .46, ry * (across ? 1.5 : 1.9)), size = Math.Min(h * .3, fs * 1.6), mx = cx;
            var near = Enumerable.Range(-5, 10).Select(d => (D: d, At: Near(r, k, d))).Where(x => x.At != null).Select(x => { var s = Shape.Of(x.At!.Value.Row.Words[x.At.Value.Word].Text.Trim(), heavy); return (x.D, x.At.Value.Row, x.At.Value.Word, Shape: s, Size: Math.Min(size, rx * 1.25 / Math.Max(1, s.Width) * 100)); }).ToArray();
            var centres = new double[near.Length]; for (int n = 1; n < near.Length; n++) centres[n] = centres[n - 1] + (near[n - 1].Shape.Width * near[n - 1].Size + near[n].Shape.Width * near[n].Size) / 200 * .86 + size * .5;
            double pos = Math.Clamp(-slide - near[0].D, 0, near.Length - 1); int at = Math.Min((int)pos, Math.Max(0, near.Length - 2)); double camera = near.Length == 1 ? 0 : Ease.Lerp(centres[at], centres[at + 1], pos - at);
            // The glass: a soft body, a bright rim and a reflection.
            Color glass = tile ? fg : Colors.White; var body = new RadialGradientBrush { GradientOrigin = new(.36, .26), Center = new(.5, .5) }; body.GradientStops.Add(new(Ink(glass, .16).Color, 0)); body.GradientStops.Add(new(Ink(glass, .05).Color, .62)); body.GradientStops.Add(new(Ink(glass, .2).Color, 1)); body.Freeze();
            dc.DrawEllipse(body, Line(glass, .42, Math.Max(1.2, h * .006)), new(mx, cy), rx, ry);
            Point Glass(Point p)
            {
                double x = (p.X - mx) / rx, y = (p.Y - cy) / ry, r2 = x * x + y * y, g = r2 >= 1 ? 1 : .8 + .52 * (1 - r2) + .2 * r2 * r2; return new(mx + (p.X - mx) * g, cy + (p.Y - cy) * g);
            }
            for (int n = 0; n < near.Length; n++)
            {
                var (d, row, j, shape, full) = near[n]; double rel = d + slide, far = Math.Abs(rel), alpha = Ease.Clamp((across ? 3.6 - far : 1.7 - far) / .7) * Ease.Lerp(1, .5, Ease.Clamp(far)); if (alpha <= 0) continue;
                double a = Age(row, j), s = full * Ease.Lerp(1, across ? .66 : .55, Ease.Clamp(far)) / 100, x = across ? cx + centres[n] - camera : mx, y = across ? cy : cy + rel * ry * .74; if (x + shape.Width * s < 0 || x - shape.Width * s > w) continue;
                var m = Matrix.Identity; m.Translate(-shape.Width / 2, 35); m.Scale(s, s); m.Translate(x, y);
                double lit = a < 0 ? 0 : Ease.Clamp(a / .12) * (1 - Ease.Clamp(far)); dc.DrawGeometry(Ink(prefs.Words ? Ease.Mix(fg, hi, lit) : fg, alpha), null, Bent(shape, m, Glass, (mx, cy, rx, ry)));
                if (far < .9 && !(d < 0 && Marked(near[Math.Min(n + 1, near.Length - 1)].Row.Words[near[Math.Min(n + 1, near.Length - 1)].Word].Text))) Icon(row.Words[j].Text, mx + rx * .74, cy - ry * .72, ry * .52, a, 1 - Ease.Clamp(far * 1.6));
            }
            if (!shines.TryGetValue((mx, cy, rx, ry), out var shine)) { if (shines.Count > 12) shines.Clear(); var arc = new StreamGeometry(); shines[(mx, cy, rx, ry)] = shine = arc; using (var o = arc.Open()) { o.BeginFigure(new(mx - rx * .8, cy - ry * .34), false, false); o.ArcTo(new(mx - rx * .3, cy - ry * .82), new(rx * .87, ry * .87), 0, false, SweepDirection.Clockwise, true, false); } arc.Freeze(); }
            dc.DrawGeometry(null, Line(glass, .5, Math.Max(2, h * .014)), shine);
        }

        /// <summary>Short phrases, each with the emoji of its strongest word above it.</summary>
        void Moments(Row r, int k)
        {
            int groups = (int)Math.Ceiling(r.Words.Length / 4.0), per = (int)Math.Ceiling(r.Words.Length / (double)groups), g = k / per; double born = Age(r, g * per), size = Math.Min(fs * 1.35, h * .27), inner = w * .9;
            void Phrase(int n, double leave)
            {
                var words = r.Words.Skip(n * per).Take(per).ToArray(); if (words.Length == 0) return; var b = Flow(words, size, inner, 2); int at = Array.FindIndex(words, x => Marked(x.Text)); double tall = b.Lines * b.Size * Lead, icon = at >= 0 ? Math.Min(size * 1.05, h * .3) : 0, lower = icon * .52;
                double x = w * .05 + (inner - b.Width) * align + b.Width / 2; Push(Move(0, -size * .7 * leave * leave), Math.Pow(1 - leave, 1.5));
                if (at >= 0) Icon(words[at].Text, x, cy + lower - tall / 2 - icon * .5, icon, Age(r, n * per + at)); Text(r, b, w * .05, inner, align, cy + lower, Way.Arrive, 1, n * per); Pop();
            }
            if (g > 0 && born < .3) Phrase(g - 1, Ease.Clamp(born / .3)); Phrase(g, 0);
        }

        /// <summary>One word lands from in front of the glass and lights up the room.</summary>
        void Flash(Row r, int k, double age, bool leaving)
        {
            double max = Math.Min(h * .46, fs * 2.5); bool icon = Marked(r.Words[k].Text); double middle = icon ? h * .54 : h * .44;
            void Big(int j, double a, double leave)
            {
                var s = Shape.Of(r.Words[j].Text.Trim().ToUpperInvariant(), heavy); double z = Math.Min(max, w * .92 / Math.Max(1, s.Width) * 100), land = Ease.Spring(a, 21, .62);
                Word(s, cx - s.Width * z / 200, middle + z * .36, z, prefs.Words ? hi : fg, Ease.Clamp(a / .06) * (1 - leave), Ease.Lerp(1.55, 1, land) - leave * .14, (1 - Ease.Clamp(a / .15)) * z * .13 + leave * z * .07);
            }
            if (age < 0) return; double glow = Math.Exp(-4.5 * age) * .34;
            if (glow > .01) { var halo = new RadialGradientBrush(Ink(hi, glow).Color, Ink(hi, 0).Color); halo.Freeze(); dc.DrawEllipse(halo, null, new(cx, middle), w * .5, h * .62); }
            if (k > 0 && age < .13) Big(k - 1, 99, age / .13); Big(k, age, 0); Icon(r.Words[k].Text, cx, h * .16, Math.Min(max * .62, h * .25), age);
            if (tile) return; var small = Flow(r.Words, Math.Min(fs * .46, h * .1), w * .9, 1); Enter(r, leaving, () => Text(r, small, w * .05, w * .9, .5, h * .9, Way.Light, .8));
        }

        /// <summary>Three drums. A word drops into its window and rolls the last one out, and the fourth window pays out an emoji.</summary>
        void Slots(Row r, int k)
        {
            double high = Math.Min(h * .66, w * .3), gap = high * .07, coin = tile ? 0 : Math.Min(high * .72, w * .15), reel = (w * .94 - (coin > 0 ? coin + gap : 0) - gap * 2) / 3, top = cy - high / 2, left = w * .03, round = high * .12; int start = k / 3 * 3; Color drum = Color.FromRgb(250, 246, 238), ink = Color.FromRgb(34, 26, 30);
            Box(left - gap, top - gap, w * .94 + gap * 2, high + gap * 2, round * 1.7, tile ? fg : dark, tile ? .16 : .5);
            for (int j = 0; j < (coin > 0 ? 4 : 3); j++)
            {
                double x = left + j * (reel + gap), wide = j == 3 ? coin : reel; var window = new RectangleGeometry(new Rect(x, top, wide, high), round, round); int n = start + j; double a = j < 3 && n < r.Words.Length ? Age(r, n) : -1;
                double glow = a < 0 ? 0 : Ease.Out(a / .15) * (1 - Ease.InOut((a - Length(r, Math.Min(n, r.Words.Length - 1))) / .4)), drop = a < 0 ? 0 : Ease.Spring(a, 16, .62);
                dc.DrawGeometry(Ink(drum, 1), null, window); dc.PushClip(window);
                void Face(Row from, int i, double y, double alpha) { var s = Shape.Of(from.Words[i].Text.Trim(), heavy); double z = Math.Min(Math.Min(fs * 1.2, high * .42), reel * .86 / Math.Max(1, s.Width) * 100); Word(s, x + (reel - s.Width * z / 100) / 2, cy + y + z * .35, z, ink, alpha); }
                if (j == 3) { int marked = Array.FindLastIndex(r.Words, k, k + 1, q => Marked(q.Text)); if (marked >= 0) Icon(r.Words[marked].Text, x + coin / 2, cy, coin * .68, Age(r, marked)); else dc.DrawEllipse(Ink(ink, .1), null, new(x + coin / 2, cy), coin * .16, coin * .16); }
                else
                {
                    var before = n - 3 >= 0 ? r : Neighbour(r, -1); int shown = n - 3; if (before != null && before != r) { shown = before.Words.Length - 1; while (shown >= 0 && shown % 3 != j) shown--; }
                    if (before != null && shown >= 0 && drop < 1) Face(before, shown, drop * high, a < 0 ? .28 : .28 * (1 - Ease.Clamp(drop))); if (a >= 0) Face(r, n, (drop - 1) * high, 1);
                }
                // The drum curves away at the top and bottom.
                var curve = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) }; foreach (var (v, at) in new[] { (.42, 0.0), (0.0, .3), (0.0, .7), (.42, 1.0) }) curve.GradientStops.Add(new(Ink(Color.FromRgb(70, 48, 40), v).Color, at)); curve.Freeze(); dc.DrawRectangle(curve, null, new Rect(x, top, wide, high));
                dc.Pop(); if (glow > .01) dc.DrawRoundedRectangle(null, Line(prefs.Words ? hi : fg, glow, high * .03), new Rect(x, top, wide, high), round, round);
            }
        }

        /// <summary>A line draws itself from word to word, and each word that is sung lights a point.</summary>
        void Figure(Row r, bool leaving)
        {
            int count = Math.Min(r.Words.Length, 40); bool web = style == "Web", tree = style == "Branches"; double unit = Math.Clamp(h / 150, .8, 3);
            var nodes = Enumerable.Range(0, count).Select(j =>
            {
                double u = (j + .5) / count, seed = Seed(j + 1 + r.Index * .33); if (web) { double turn = u * Math.Tau - Math.PI / 2 + Math.Sin(t * .15) * .06; return new Point(cx + w * .44 * Math.Cos(turn), cy + h * .44 * Math.Sin(turn)); }
                return new Point(w * (.05 + .9 * u), h * (tree ? .32 + .09 * Math.Sin(j * 1.9 + r.Index) : .1 + .36 * seed) + Math.Sin(t * .7 + j * 1.3) * h * .012);
            }).ToArray();
            var centre = new Point(cx, cy); Point Hub(int j) => centre + (nodes[j] - centre) * .82;
            if (!web && !tree) for (int n = 0; n < (tile ? 26 : 60); n++) dc.DrawEllipse(Ink(fg, .1 + .3 * Seed(n + 7.1) * (.6 + .4 * Math.Sin(t * (.6 + Seed(n)) + n))), null, new(w * Seed(n * 1.7 + 3), h * .62 * Seed(n * 2.9 + 5)), unit * (.4 + .5 * Seed(n + .5)), unit * (.4 + .5 * Seed(n + .5)));
            for (int j = 0; j < count; j++)
            {
                double a = Age(r, j), g = leaving ? 1 : Ease.Out(a / .34), hot = a < 0 ? 0 : 1 - Ease.InOut((a - Length(r, j)) / .6); Color c = Ease.Mix(fg, hi, .35 + .65 * hot);
                dc.DrawEllipse(Ink(muted, .32 * (1 - g)), null, nodes[j], 1.7 * unit, 1.7 * unit); if (g <= 0) continue;
                if (web)
                {
                    dc.DrawLine(Line(c, .5 + .4 * hot, 1.2 * unit), Hub(j), Hub(j) + (nodes[j] - Hub(j)) * g);
                    void Thread(int i, int q, double ring) { Point from = Hub(i) + (nodes[i] - Hub(i)) * ring, to = Hub(q) + (nodes[q] - Hub(q)) * ring, mid = from + (to - from) / 2, sag = mid + (centre - mid) * .06; Curve(from, sag, sag, to, g, Line(c, .3 + .3 * hot, unit)); }
                    foreach (double ring in new[] { 0, .5, 1 }) { if (j > 0) Thread(j - 1, j, ring); if (j == count - 1 && count > 2) Thread(j, 0, ring); }
                }
                else if (tree)
                {
                    var from = j == 0 ? new Point(0, nodes[0].Y) : nodes[j - 1]; double bend = (nodes[j].X - from.X) * .5, up = j % 2 == 0 ? -1 : 1, twig = leaving ? 1 : Ease.Out((a - .12) / .5), reach = h * .12; var tip = nodes[j] + new Vector(reach * .7, up * reach);
                    Curve(from, new(from.X + bend, from.Y), new(nodes[j].X - bend, nodes[j].Y), nodes[j], g, Line(c, .85, 2.4 * unit)); if (twig <= 0) continue;
                    Curve(nodes[j], nodes[j] + new Vector(reach * .5, 0), tip + new Vector(-reach * .1, -up * reach * .5), tip, twig, Line(c, .7, 1.5 * unit));
                    // A leaf opens at the end of every twig.
                    double leaf = Ease.Spring(a - .35, 14, .55) * reach * .3; if (leaving) leaf = reach * .3; if (leaf <= 0) continue; var m = Matrix.Identity; m.Rotate(up * 55 + Math.Sin(t + j) * 5); m.Translate(tip.X, tip.Y); Push(m); dc.DrawEllipse(Ink(Ease.Mix(hi, fg, Seed(j + 2) * .4), .95), null, new(leaf * .8, 0), leaf, leaf * .46); Pop(); continue;
                }
                else if (j > 0) dc.DrawLine(Line(c, .55, 1.2 * unit), nodes[j - 1], nodes[j - 1] + (nodes[j] - nodes[j - 1]) * g);
                double pop = leaving || !animate ? 1 : Ease.Spring(a - (j > 0 ? .14 : 0), 18, .45), dot = 3 * unit * pop * (1 + .5 * hot); if (pop <= 0) continue;
                if (hot > 0) { var halo = new RadialGradientBrush(Ink(hi, .55 * hot).Color, Ink(hi, 0).Color); halo.Freeze(); dc.DrawEllipse(halo, null, nodes[j], dot * 4, dot * 4); }
                if (web) dc.DrawEllipse(Ink(c, 1), null, nodes[j], dot, dot); else Spark(nodes[j], dot * 1.7, c);
            }
            if (web) Text(r, Flow(r.Words, fs, w * .52, 3), cx - w * .26, w * .52, .5, cy, Way.Arrive); else Text(r, Flow(r.Words, fs, w * .92, 2), w * .04, w * .92, align, h * .75, Way.Arrive);
        }
        /// <summary>A four-pointed star.</summary>
        void Spark(Point p, double size, Color c)
        {
            var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new(p.X, p.Y - size), true, true); foreach (var (x, y) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) }) o.QuadraticBezierTo(p, new(p.X + x * size, p.Y + y * size), false, true); }
            g.Freeze(); dc.DrawGeometry(Ink(c, 1), null, g); dc.DrawEllipse(Ink(c, 1), null, p, size * .3, size * .3);
        }
        /// <summary>Draws the first part of a cubic curve.</summary>
        void Curve(Point a, Point b, Point c, Point d, double g, Pen pen)
        {
            static Point Mid(Point p, Point q, double u) => p + (q - p) * u; Point ab = Mid(a, b, g), bc = Mid(b, c, g), cd = Mid(c, d, g), abc = Mid(ab, bc, g), bcd = Mid(bc, cd, g);
            var s = new StreamGeometry(); using (var o = s.Open()) { o.BeginFigure(a, false, false); o.BezierTo(ab, abc, Mid(abc, bcd, g), true, true); } s.Freeze(); dc.DrawGeometry(null, pen, s);
        }

        /// <summary>Dust leaves a playing record, or a rose, and settles as the word being sung. It parts around the pointer.</summary>
        void Dust(Row r, int k, double age, bool leaving)
        {
            bool rose = style == "Rose"; Point cursor = new(-1e4, -1e4); if (view.IsMouseOver) cursor = Mouse.GetPosition(view); else if ((view.Overlay || view.Wall) && !view.Sample && PresentationSource.FromVisual(view) != null) { var pt = System.Windows.Forms.Cursor.Position; cursor = view.PointFromScreen(new Point(pt.X, pt.Y)); }
            double radius = Math.Min(h * .42, w * .17), hubX = w * .2, reach = Math.Max(34, h * .22), grain = Math.Clamp(h / 230, .6, 2), spin = t * .5; var hub = new Point(hubX, cy);
            Point Away(Point p) { var v = p - cursor; double d = v.Length; if (d >= reach || d < .01) return p; double push = 1 - d / reach; return p + v / d * push * push * reach * .6; }
            Point Home(int j, int of)
            {
                double turn = j * 2.399963 + spin, far = Math.Sqrt((j + .5) / of); if (rose) far *= .34 + .66 * Math.Pow(Math.Abs(Math.Cos(2.5 * (turn - spin * .7))), .7); return new(hubX + radius * far * Math.Cos(turn) + (rose ? Math.Sin(t * .8) * .08 * radius : 0), cy + radius * far * Math.Sin(turn));
            }
            int total = tile ? 240 : 460; if (leaving) { }
            else if (rose) for (int j = 0; j < total; j++) Stamp((j % 3 == 0 ? fg : hi, j % 3 == 2 ? .55 : .95), Away(Home(j, total)), grain * (1.25 + .4 * Math.Sin(j * 1.7 + t * 2.2)));
            else
            {
                // A pressed record with the cover for its label. The light on the grooves stands still while it turns.
                dc.DrawEllipse(Ink(Color.FromRgb(14, 14, 17), 1), Line(Colors.White, .16, 1), hub, radius, radius); for (int n = 0; n < 9; n++) { double g = radius * (.44 + .06 * n); dc.DrawEllipse(null, Line(Colors.White, n % 3 == 2 ? .13 : .06, 1), hub, g, g); }
                foreach (int side in new[] { -1, 1 }) { var light = new StreamGeometry(); using (var o = light.Open()) { double from = -.95 + (side < 0 ? Math.PI : 0), to = from + .42; Point On(double a, double q) => new(hubX + Math.Cos(a) * q, cy + Math.Sin(a) * q); o.BeginFigure(On(from, radius * .42), true, true); o.LineTo(On(from, radius * .98), false, false); o.ArcTo(On(to, radius * .98), new(radius, radius), 0, false, SweepDirection.Clockwise, false, false); o.LineTo(On(to, radius * .42), false, false); } light.Freeze(); dc.DrawGeometry(Ink(Colors.White, .1), null, light); }
                var turned = Matrix.Identity; turned.RotateAt(spin * 57.3 * 2.2, hubX, cy); Push(turned); var label = radius * .38; if (!tile && host.Cover.Background is { } cover) { dc.PushOpacity(fade); dc.DrawEllipse(cover, null, hub, label, label); dc.Pop(); } else { dc.DrawEllipse(Ink(hi, 1), null, hub, label, label); Box(hubX - label * .5, cy + label * .4, label, label * .12, 2, dark, .5); } Pop(); dc.DrawEllipse(Ink(dark, 1), null, hub, radius * .035, radius * .035);
            }
            double left = w * .42, room = w * .55, size = Math.Min(fs * 1.9, h * .46), middle = cy - (tile ? 0 : h * .07);
            void Swarm(int j, double a, double leave)
            {
                var s = Shape.Of(r.Words[j].Text.Trim(), heavy); double z = Math.Min(size, room / Math.Max(1, s.Width) * 100), k2 = z / 100, x = left + (room - s.Width * k2) / 2, y = middle + z * .35; var dots = s.Dots(); double step = k2 * (dots.Length > 0 ? Math.Sqrt(s.Outline.Bounds.Width * s.Outline.Bounds.Height * .42 / dots.Length) : 1); var brush = (prefs.Words ? hi : fg, 1 - leave);
                for (int n = 0; n < dots.Length; n++)
                {
                    double seed = n * .618034 % 1, u = Ease.Out((a - seed * .12) / .4); if (u <= 0) continue; var goal = new Point(x + dots[n].X * k2, y + dots[n].Y * k2 - leave * leave * h * .1 * seed); var from = Home((int)(n * 7919L % total), total); var p = from + (goal - from) * u; p.Y -= Math.Sin(u * Math.PI) * h * .1 * (seed - .5); Stamp(brush, Away(p), Ease.Lerp(grain, step * .56, u));
                }
            }
            if (k > 0 && age < .2 && !leaving) Swarm(k - 1, 99, Ease.Clamp(age / .2)); if (age >= 0) Swarm(k, age, 0);
            if (!tile) Enter(r, leaving, () => Text(r, Flow(r.Words, Math.Min(fs * .5, h * .12), room, 2), left, room, .5, h * .84, Way.Light, .85));
        }
    }
}
