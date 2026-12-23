using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Luma;

public partial class Player
{
    static readonly string[] Styles = { "Classic", "Karaoke", "Silk", "Messages", "Butter", "Fisheye", "Fisheye Visual", "Codestyle", "Codestyle Visual", "Flashbang", "Flashbang Visual", "Fishbang", "Slot Machine", "Song Wall", "Wall", "Branches", "Constellation", "Web", "Record", "Magnetic Rose" };
    static readonly Cue[] Samples = Parse("[00:00]A little light across the room\n[00:04]Watch the words move with the beat\n[00:08]Keep the music close\n[00:12]Let the morning find us here");
    static readonly Stopwatch motion = Stopwatch.StartNew();
    static readonly Dictionary<string, string> Symbols = new()
    {
        ["light"] = "☀",
        ["night"] = "☾",
        ["heart"] = "♥",
        ["love"] = "♥",
        ["rain"] = "☂",
        ["sun"] = "☀",
        ["moon"] = "☾",
        ["music"] = "♫",
        ["beat"] = "♪",
        ["star"] = "★",
        ["stars"] = "✦",
        ["morning"] = "☀",
        ["home"] = "⌂",
        ["world"] = "◎",
        ["time"] = "◷",
        ["fly"] = "✈",
        ["snow"] = "❄",
        ["flower"] = "✿",
        ["fire"] = "♨",
        ["you"] = "♡",
        ["eyes"] = "◉",
        ["watch"] = "◷",
        ["close"] = "♡",
        ["lightning"] = "ϟ",
        ["sky"] = "☁",
        ["water"] = "≈",
        ["room"] = "⌂",
        ["move"] = "➜"
    };
    static string Symbol(string word) => Symbols.GetValueOrDefault(NormalizeName(word), "");
    /// <summary>The longest a word is expected to be sung for, in seconds.</summary>
    static double Pace(string word) => word.Trim().Sum(x => x is >= '\u2E80' and <= '\u9FFF' ? .25 : .06) + .2;
    static Word[] Timings(Cue c, double end)
    {
        if (c.Words is { Length: > 0 }) return c.Words.Where(x => !string.IsNullOrWhiteSpace(x.Text)).ToArray();
        var parts = Regex.Matches(c.Text, @"[\u2E80-\u9FFF]{1,2}[\u3001\u3002]?\s*|[^\s\u2E80-\u9FFF]+\s*").Select(x => x.Value).ToArray();
        // The next line often starts long after this one has been sung, so words keep a natural singing pace instead of filling the gap.
        var pace = parts.Select(Pace).ToArray();
        double total = pace.Sum(), fit = Math.Min(1, (end - c.Time) * .92 / Math.Max(.01, total)), at = c.Time;
        return parts.Select((x, i) => { double start = at; at += pace[i] * fit; return new Word(start, x); }).ToArray();
    }

    /// <summary>One lyric line with its word timings and the time the next line begins.</summary>
    sealed record Row(int Index, double Time, double End, Word[] Words);
    readonly ConditionalWeakTable<Cue, Row> timedRows = new();
    Row? RowAt(Cue[] rows, int i, double songEnd)
    {
        if (i < 0 || i >= rows.Length || string.IsNullOrWhiteSpace(rows[i].Text)) return null;
        var cue = rows[i];
        double end = i + 1 < rows.Length ? rows[i + 1].Time : songEnd > cue.Time ? songEnd : cue.Time + 4;
        if (timedRows.TryGetValue(cue, out var row) && row.End == end && row.Index == i) return row;
        row = new Row(i, cue.Time, end, Timings(cue, end));
        if (row.Words.Length == 0) return null;
        timedRows.AddOrUpdate(cue, row);
        return row;
    }

    // Windows reports the position a couple of times a second. The lyrics run on a local clock that is eased towards it.
    double live, liveStamp;
    // Words take a moment to spring in or be typed, so they set off just before they are sung.
    const double Early = .1;
    double? frozen;
    double LiveTime()
    {
        double wall = motion.Elapsed.TotalSeconds, dt = wall - liveStamp; liveStamp = wall;
        if (clock.IsRunning) return live = clock.Elapsed.TotalSeconds % duration;
        double target = seconds + (playing ? Math.Min(1.2, sincePoll.Elapsed.TotalSeconds) : 0);
        if (playing) live += dt;
        double miss = target - live;
        return live = Math.Abs(miss) > .35 || dt > .3 ? target : live + miss * (1 - Math.Exp(-dt * 4));
    }

    internal void Paint(LyricView view, DrawingContext dc)
    {
        bool tile = view.Tile != null, demo = tile || view.Sample && cues.Length == 0;
        var rows = demo ? Samples : cues;
        if (rows.Length == 0) return;
        double wall = frozen ?? motion.Elapsed.TotalSeconds;
        double now = tile && !view.Live ? 9.9 : demo ? frozen ?? (wall + 20 + shift) % 16 : (frozen ?? (clock.IsRunning || desktop ? LiveTime() : seconds)) + shift + Early;
        int i = Array.FindLastIndex(rows, c => c.Time <= now);
        var score = new Score(this, view, dc, rows, demo ? 16 : duration, now, wall);
        if (i >= 0) score.Draw(i);
        score.Wait(i);
    }

    enum Way { Light, Arrive, Focus, Letters }

    sealed class Score
    {
        readonly Player host; readonly LyricView view; readonly DrawingContext dc; readonly Preferences prefs;
        readonly Cue[] rows; readonly double songEnd, now, t, w, h, cx, cy, fs, align;
        readonly string style; readonly bool tile, animate, compact;
        readonly Color fg, hi, muted;
        readonly Typeface face, heavy;
        static readonly Typeface icons = new("Segoe UI Symbol");
        static readonly Color dark = Color.FromRgb(16, 13, 18);
        readonly Stack<(Matrix, double)> saved = new();
        Matrix place = Matrix.Identity; double fade = 1;

        public Score(Player host, LyricView view, DrawingContext dc, Cue[] rows, double songEnd, double now, double wall)
        {
            this.host = host; this.view = view; this.dc = dc; this.rows = rows; this.songEnd = songEnd; this.now = now; prefs = host.prefs;
            w = view.ActualWidth; h = view.ActualHeight; cx = w / 2; cy = h / 2;
            tile = view.Tile != null; style = view.Tile ?? prefs.Style; compact = !tile && h < 110;
            animate = prefs.Motion && SystemParameters.ClientAreaAnimation;
            t = animate ? wall : 0; align = prefs.Align / 2.0;
            fs = tile ? Math.Min(25, w * .09) : Math.Min(prefs.Size * (view.Sample ? Math.Clamp(w / 605, 1.1, 2.25) : view.Wall ? Math.Clamp(w / 720, 1, 3.4) : 1), h * (compact ? .57 : .30));
            var (a, b, c) = host.Inks(); fg = ((SolidColorBrush)a).Color; hi = ((SolidColorBrush)b).Color; muted = ((SolidColorBrush)c).Color;
            string font = style.StartsWith("Code") ? "Cascadia Mono, Consolas" : prefs.Font == "Segoe UI" ? Shape.Display : prefs.Font + ", Segoe UI";
            var slant = prefs.Italic ? FontStyles.Italic : FontStyles.Normal;
            face = new(new FontFamily(font), slant, prefs.Bold ? FontWeights.Bold : FontWeights.Medium, FontStretches.Normal);
            heavy = new(new FontFamily(prefs.Font == "Segoe UI" ? "Segoe UI" : font), slant, FontWeights.Black, FontStretches.Normal);
        }

        // ---- drawing -------------------------------------------------------------------------------------------
        void Push(Matrix m, double alpha = 1)
        {
            saved.Push((place, fade)); dc.PushTransform(new MatrixTransform(m)); place = m * place; fade *= alpha;
        }
        void Pop() { dc.Pop(); (place, fade) = saved.Pop(); }
        static Matrix Move(double x, double y) => new(1, 0, 0, 1, x, y);
        static Matrix Zoom(double s, double x, double y) { var m = Matrix.Identity; m.ScaleAt(s, s, x, y); return m; }
        static readonly Dictionary<Color, SolidColorBrush> inks = new();
        SolidColorBrush Ink(Color c, double alpha)
        {
            c.A = (byte)(Ease.Clamp(alpha * fade) * 255);
            if (inks.TryGetValue(c, out var held)) return held;
            if (inks.Count > 600) inks.Clear();
            var b = new SolidColorBrush(c); b.Freeze(); return inks[c] = b;
        }
        Pen Line(Color c, double alpha, double thick)
        {
            var p = new Pen(Ink(c, alpha), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p;
        }
        void Put(Geometry g, Matrix m, Brush brush, double blur = 0)
        {
            var target = dc; Matrix all = m;
            if (blur > .6)
            {
                if (host.quality > 0) { if (brush is SolidColorBrush { Color.A: < 90 }) return; blur = 0; }
                else
                if (view.Soft(blur) is { } layer) { target = layer; all = m * place; }
                else if (brush is SolidColorBrush { Color.A: < 90 }) return; // faint and unblurred would look like a mistake
            }
            target.PushTransform(new MatrixTransform(all)); target.DrawGeometry(brush, null, g); target.Pop();
        }
        static Matrix At(Shape s, double x, double baseline, double size, double scale = 1)
        {
            var m = Matrix.Identity; m.ScaleAt(scale, scale, s.Width / 2, -34); m.Scale(size / 100, size / 100); m.Translate(x, baseline); return m;
        }
        void Word(Shape s, double x, double baseline, double size, Color c, double alpha, double scale = 1, double blur = 0)
        {
            if (alpha * fade > .004) Put(s.Outline, At(s, x, baseline, size, scale), Ink(c, alpha), blur);
        }
        void Box(double x, double y, double width, double height, double radius, Color c, double alpha)
        {
            if (width > 0 && height > 0) dc.DrawRoundedRectangle(Ink(c, alpha), null, new Rect(x, y, width, height), Math.Min(radius, height / 2), Math.Min(radius, height / 2));
        }
        /// <summary>A symbol springs in with its word. Words without a symbol draw nothing.</summary>
        bool Icon(string word, double x, double y, double size, double age, double leave = 0)
        {
            string code = Symbol(word); if (code == "" || age < 0) return false;
            var s = Shape.Of(code, icons); var b = s.Outline.Bounds; if (b.IsEmpty) return false;
            double u = animate ? Ease.Spring(age, 15, .5) : 1, k = size / Math.Max(b.Width, b.Height) * (.4 + .6 * u);
            var m = Matrix.Identity; m.Translate(-b.X - b.Width / 2, -b.Y - b.Height / 2); m.Scale(k, k); m.Rotate((1 - u) * -35); m.Translate(x, y - leave * size * .5);
            Put(s.Outline, m, Ink(hi, Ease.Clamp(age / .12) * (1 - leave))); return true;
        }

        // ---- timing --------------------------------------------------------------------------------------------
        Row? Get(int i) => host.RowAt(rows, i, songEnd);
        double Age(double start) => animate ? now - start : now >= start ? 99 : -1;
        double Age(Row r, int j) => Age(r.Words[j].Start);
        static double Length(Row r, int j) => Math.Clamp((j + 1 < r.Words.Length ? r.Words[j + 1].Start : r.End) - r.Words[j].Start, .1, 1.3);
        int Current(Row r) => Math.Max(0, Array.FindLastIndex(r.Words, x => x.Start <= now));
        /// <summary>Steps through words regardless of the lines they are on.</summary>
        (Row Row, int Word)? Near(Row r, int k, int d)
        {
            k += d; var row = r;
            while (k < 0) { row = Neighbour(row, -1); if (row == null) return null; k += row.Words.Length; }
            while (k >= row.Words.Length) { k -= row.Words.Length; row = Neighbour(row, 1); if (row == null) return null; }
            return (row, k);
        }
        Row? Neighbour(Row r, int step)
        {
            for (int i = r.Index + step; i >= 0 && i < rows.Length; i += step) if (Get(i) is { } found) return found;
            return null;
        }

        // ---- type ----------------------------------------------------------------------------------------------
        readonly record struct Item(Shape Shape, int Word, double X, int Line, bool Back = false);
        static bool Backward(string text) => text.FirstOrDefault(char.IsLetter) is >= '\u0590' and < '\u0900' or >= '\uFB1D' and < '\uFEFF';
        sealed record Block(Item[] Items, double Size, double[] Widths, Word[] Words)
        {
            public int Lines => Widths.Length;
            public double Width => Widths.Max();
        }
        const double Lead = 1.12;
        // Laying out a line is the same work every frame, so keep the few lines on screen.
        static readonly Dictionary<(Word, Word, int, double, double, int, Typeface), Block> laid = new();
        Block Flow(Word[] words, double size, double max, int lines)
        {
            var key = (words[0], words[^1], words.Length, size, max, lines, face);
            if (laid.TryGetValue(key, out var held) && held.Words.SequenceEqual(words)) return held;
            if (laid.Count > 80) laid.Clear();
            return laid[key] = Arrange(words, size, max, lines);
        }
        Block Arrange(Word[] words, double size, double max, int lines)
        {
            var type = face;
            var shapes = words.Select(x => Shape.Of(x.Text.Trim(), type)).ToArray();
            double space = Shape.Of("n n", type).Width - Shape.Of("nn", type).Width;
            bool Gap(int j) => j > 0 && (char.IsWhiteSpace(words[j - 1].Text[^1]) || char.IsWhiteSpace(words[j].Text[0]));
            bool Break(int j) => Gap(j) || words[j].Text[0] >= 0x2E80;
            (Item[], double[]) Wrap(double limit)
            {
                var items = new Item[words.Length]; var widths = new List<double>(); double x = 0;
                for (int j = 0; j < words.Length; j++)
                {
                    double gap = Gap(j) ? space : 0, need = shapes[j].Width;
                    for (int n = j + 1; n < words.Length && !Break(n); n++) need += shapes[n].Width;
                    if (x > 0 && Break(j) && x + gap + need > limit) { widths.Add(x); x = 0; }
                    if (x > 0) x += gap;
                    items[j] = new(shapes[j], j, x, widths.Count); x += shapes[j].Width;
                }
                widths.Add(x); return (items, widths.ToArray());
            }
            var best = Wrap(max * 100 / size);
            for (int n = 0; n < 40 && (best.Item2.Length > lines || best.Item2.Max() * size / 100 > max + 1); n++) { size *= .94; best = Wrap(max * 100 / size); }
            if (best.Item2.Length > 1)
            {
                // Balance the line lengths so a short last word is not stranded.
                double lo = best.Item2.Sum() / best.Item2.Length * .9, high = max * 100 / size; int count = best.Item2.Length;
                for (int n = 0; n < 7; n++) { double mid = (lo + high) / 2; if (Wrap(mid).Item2.Length <= count) high = mid; else lo = mid; }
                best = Wrap(high);
            }
            double k = size / 100;
            // Right-to-left lines run from the right edge.
            if (words.Any(x => Backward(x.Text))) best.Item1 = best.Item1.Select(x => x with { X = best.Item2[x.Line] - x.X - x.Shape.Width, Back = true }).ToArray();
            return new(best.Item1.Select(x => x with { X = x.X * k }).ToArray(), size, best.Item2.Select(x => x * k).ToArray(), words);
        }
        static double Baseline(Block b, int line, double middle) => middle + (line - (b.Lines - 1) / 2.0) * b.Size * Lead + b.Size * .335;

        void Text(Row r, Block b, double left, double width, double side, double middle, Way way, double focus = 1, int first = 0)
        {
            foreach (var item in b.Items)
            {
                int j = item.Word + first; double a = Age(r, j), d = Length(r, j), size = b.Size;
                double x = left + (width - b.Widths[item.Line]) * side + item.X, y = Baseline(b, item.Line, middle);
                Color sung = prefs.Words ? Ease.Mix(hi, fg, Ease.InOut((a - d) / .5)) : fg;
                switch (way)
                {
                    case Way.Light:
                        Color rest = Ease.Mix(muted, fg, focus); double low = Ease.Lerp(.62, .36, focus), full = Ease.Lerp(.62, 1, focus);
                        if (!prefs.Words) { Word(item.Shape, x, y, size, rest, full); break; }
                        if (a > 0) y -= size * .05 * Ease.Out(a / .22) * (1 - Ease.InOut((a - d) / .5)) * focus;
                        double p = Ease.Clamp(a / (d * .85));
                        if (p < 1) Word(item.Shape, x, y, size, rest, low);
                        if (p <= 0) break;
                        sung = Ease.Mix(muted, sung, focus);
                        if (p >= 1) { Word(item.Shape, x, y, size, sung, full); break; }
                        double edge = -.18 + p * 1.36;
                        var sweep = new LinearGradientBrush(Ink(sung, full).Color, Ink(sung, 0).Color, new Point(item.Back ? 1.18 - edge : edge - .18, 0), new Point(item.Back ? .82 - edge : edge + .18, 0)); sweep.Freeze();
                        Put(item.Shape.Outline, At(item.Shape, x, y, size), sweep);
                        break;
                    case Way.Arrive:
                        if (a < 0) break;
                        double u = Ease.Spring(a);
                        Word(item.Shape, x, y + (1 - u) * size * .5, size, sung, Ease.Clamp(a / .14), .5 + .5 * u, (1 - Ease.Clamp(a / .2)) * size * .16);
                        break;
                    case Way.Focus:
                        double q = Ease.Out((a + .16) / .46), near = Ease.InOut((a + 1.5) / .8);
                        if (a > 90) q = 1;
                        Word(item.Shape, x, y, size, sung, Ease.Lerp(.3 * near, 1, q), Ease.Lerp(1.07, 1, q), (1 - q) * size * .3);
                        break;
                    default:
                        double step = Math.Min(.035, d * .6 / item.Shape.Letters.Length);
                        if (a > .8 || !animate) { if (a >= 0) Word(item.Shape, x, y, size, Ease.Mix(muted, sung, focus), Ease.Lerp(.5, 1, focus)); break; }
                        for (int n = 0; n < item.Shape.Letters.Length; n++)
                        {
                            var (outline, at, lw) = item.Shape.Letters[n]; double la = a - n * step; if (la <= 0) break;
                            double s = Ease.Spring(la, 20, .5); var m = Matrix.Identity;
                            m.ScaleAt(.3 + .7 * s, .3 + .7 * s, lw / 2, 0); m.Translate(at, (1 - s) * 22); m.Scale(size / 100, size / 100); m.Translate(x, y);
                            Put(outline, m, Ink(sung, Ease.Clamp(la / .08)));
                        }
                        break;
                }
            }
        }

        // ---- scenes --------------------------------------------------------------------------------------------
        public void Draw(int i)
        {
            bool dots = !compact && style is "Record" or "Magnetic Rose";
            if (dots) (view.Dots ??= new()).Begin(w, h, VisualTreeHelper.GetDpi(view).DpiScaleX * (host.quality > 1 ? .6 : 1)); else view.Dots = null;
            if (prefs.Shadow) Box(0, 0, w, h, 18, Colors.Black, .36);
            else if (view.Overlay)
            {
                // A feathered pool of shade keeps the type readable on bright windows without a visible box.
                var shade = new RadialGradientBrush(Color.FromArgb(120, 0, 0, 0), Colors.Transparent); shade.GradientStops.Insert(1, new(Color.FromArgb(84, 0, 0, 0), .5)); shade.Freeze();
                dc.DrawRectangle(shade, null, new Rect(0, 0, w, h));
            }
            var row = Get(i);
            bool rolls = !compact && style is "Classic" or "Silk" && prefs.Context && !compact || !compact && style is "Song Wall" or "Wall" or "Messages" or "Fisheye" or "Fisheye Visual" or "Fishbang" or "Codestyle" or "Codestyle Visual" or "Slot Machine";
            double since = now - rows[i].Time;
            if (animate && (!rolls || row == null) && since < .22 && Get(i - 1) is { } gone)
            {
                double u = since / .22;
                Push(Move(0, -fs * .6 * Ease.Out(u)), Math.Pow(1 - u, 1.8)); Scene(gone, true); Pop();
            }
            if (row != null) Scene(row, false);
            if (dots) view.Dots!.Draw(dc);
        }

        /// <summary>Three dots fill during an intro or a break, so the screen shows when the singing starts.</summary>
        public void Wait(int i)
        {
            if (compact || i + 1 >= rows.Length || i >= 0 && !string.IsNullOrWhiteSpace(rows[i].Text)) return;
            double from = i < 0 ? 0 : rows[i].Time, to = rows[i + 1].Time, span = to - from; if (span < 4) return;
            double shown = Ease.InOut((now - from) / .8) * (1 - Ease.Clamp((now - to + .35) / .3)); if (shown <= 0) return;
            double size = fs * .15, breath = animate ? 1 + .1 * Math.Sin(t * 2.4) : 1, gap = size * 3.4, left = align < .25 ? w * .06 + size : align > .75 ? w * .94 - size - gap * 2 : cx - gap;
            for (int n = 0; n < 3; n++)
            {
                double fill = Ease.Clamp((now - from) / (span - .4) * 3 - n), radius = size * breath * (.86 + .14 * fill);
                dc.DrawEllipse(Ink(Ease.Mix(muted, hi, fill), shown * Ease.Lerp(.35, 1, fill)), null, new(left + n * gap, cy), radius, radius);
            }
        }

        /// <summary>Unsung text waits for the previous line to clear, then rises into place.</summary>
        void Enter(Row r, bool leaving, Action draw)
        {
            double a = leaving ? 99 : Age(r.Time), u = Ease.Out((a - .06) / .4);
            Push(Move(0, fs * .4 * (1 - u)), Ease.Clamp((a - .06) / .18)); draw(); Pop();
        }

        void Scene(Row r, bool leaving)
        {
            if (compact) { Enter(r, leaving, () => Text(r, Flow(r.Words, fs, w - 10, 1), 5, w - 10, align, cy, Way.Light)); return; }
            int k = Current(r); double age = Age(r, k), part = Ease.Clamp(age / Length(r, k));
            string word = r.Words[k].Text.Trim();
            double pad = Math.Max(6, w * .03), inner = w - pad * 2;
            switch (style)
            {
                case "Fisheye" or "Fisheye Visual": Lens(r, k, false); break;
                case "Fishbang": Lens(r, k, true); break;
                case "Messages": Bubbles(r); break;
                case "Song Wall": Roll(r, h * .2, 2, .62, Math.Min(fs, h * .17), 1, Way.Light, _ => 0); break;
                case "Wall": Roll(r, h * .27, 3, .8, Math.Min(fs * 1.15, h * .23), 1, Way.Letters, n => Math.Sin(t * .5 + n * 1.7) * w * .035); break;
                case "Karaoke":
                    var line = Flow(r.Words, Math.Min(fs * 1.25, h * .3), inner, 2);
                    double track = Math.Min(inner, Math.Max(80, line.Width)), left = pad + (inner - track) * align, thick = Math.Max(3, fs * .07), done = Ease.Clamp((k + part) / r.Words.Length);
                    double bar = cy - h * .03 + line.Lines * line.Size * Lead / 2 + fs * .3;
                    Enter(r, leaving, () =>
                    {
                        Text(r, line, pad, inner, align, cy - h * .03, Way.Light);
                        Box(left, bar, track, thick, thick, fg, .16); Box(left, bar, Math.Max(thick, track * done), thick, thick, hi, 1);
                    });
                    break;
                case "Butter": Phrases(r, k); break;
                case "Codestyle" or "Codestyle Visual": Code(r, k, age); break;
                case "Flashbang" or "Flashbang Visual": Bang(r, k, age, leaving); break;
                case "Slot Machine": Reels(r, k); break;
                case "Constellation" or "Branches" or "Web": Path(r, k, age, leaving); break;
                case "Record" or "Magnetic Rose": Particles(r, k, age, leaving); break;
                case "Silk" when !prefs.Context: Text(r, Flow(r.Words, fs * 1.15, inner, 3), pad, inner, align, cy, Way.Focus); break;
                case "Silk": Roll(r, h * .34, 1, .5, fs * 1.1, 2, Way.Focus, _ => 0); break;
                case "Classic" when prefs.Context: Roll(r, h * .33, 1, .54, fs, 2, Way.Light, _ => 0); break;
                default: Enter(r, leaving, () => Text(r, Flow(r.Words, fs, inner, 2), pad, inner, align, cy, Way.Light)); break;
            }
        }

        /// <summary>A column of lines that glides up as each new line begins.</summary>
        void Roll(Row r, double spacing, int reach, double small, double size, int lines, Way way, Func<int, double> drift)
        {
            double pad = Math.Max(6, w * .05), inner = w - pad * 2, slide = 0;
            for (var (x, n) = ((Row?)r, 0); x != null && n < 4; x = Neighbour(x, -1), n++) slide += Ease.Settle(Age(x.Time), 8);
            for (int d = -reach - 1; d <= reach + 1; d++)
            {
                var row = r; for (int n = 0; n < Math.Abs(d) && row != null; n++) row = Neighbour(row, Math.Sign(d));
                if (row == null || way != Way.Light && d > 0) continue;
                double rel = d + slide, far = Math.Abs(rel), focus = way != Way.Light && d == 0 ? 1 : Ease.InOut(1 - far), alpha = Ease.Clamp((reach + .75 - far) / .75);
                if (alpha <= 0) continue;
                double middle = cy + rel * spacing + (way == Way.Letters ? spacing * .85 : way == Way.Focus ? h * .08 : 0);
                var block = Flow(row.Words, size, inner / (way == Way.Letters ? 1.08 : 1), lines);
                Push(Zoom(Ease.Lerp(small, 1, focus), pad + inner * align, middle), alpha);
                if (way == Way.Focus && d < 0) Text(row, block, pad, inner, align, middle, Way.Light, focus);
                else Text(row, block, pad + drift(row.Index), inner, align, middle, way, focus);
                Pop();
            }
        }

        /// <summary>Words pass a real lens: outlines are bent point by point, so letters bulge towards the middle.</summary>
        void Lens(Row r, int k, bool across)
        {
            double slide = 0;
            for (int d = 0; d > -5; d--) if (Near(r, k, d) is { } x) slide += 1 - Ease.Spring(Age(x.Row, x.Word), 15, .74);
            double size = across ? Math.Min(h * .42, fs * 1.7) : Math.Min(h * .37, fs * 1.75), tilt = animate ? Math.Sin(t * .9) * .035 : 0;
            var near = Enumerable.Range(-4, 8).Select(d => (D: d, At: Near(r, k, d))).Where(x => x.At != null)
                .Select(x => { var s = Shape.Of(x.At!.Value.Row.Words[x.At.Value.Word].Text.Trim(), face); return (x.D, x.At.Value.Row, x.At.Value.Word, Shape: s, Size: Math.Min(size, w * .6 / Math.Max(1, s.Width) * 100)); }).ToArray();
            double Scale(double far) => Ease.Lerp(1, across ? .42 : .6, Ease.Clamp(far));
            double[] centres = new double[near.Length];
            if (across)
                for (int n = 1; n < near.Length; n++)
                    centres[n] = centres[n - 1] + (near[n - 1].Shape.Width * near[n - 1].Size + near[n].Shape.Width * near[n].Size) / 200 * .72 + size * .32;
            double camera = 0;
            if (across)
            {
                double pos = Math.Clamp(-slide - near[0].D, 0, near.Length - 1); int n = Math.Min((int)pos, near.Length - 2);
                camera = near.Length == 1 ? 0 : Ease.Lerp(centres[n], centres[n + 1], pos - n);
            }
            double rx = across ? w * .5 : Math.Max(w * .34, size * 2), ry = h * .5;
            Point Glass(Point p)
            {
                double x = (p.X - cx) / rx, y = (p.Y - cy) / ry, r2 = x * x + y * y, g = 1 + .26 * Math.Max(0, 1 - r2) - .05;
                return new(cx + (p.X - cx) * g, cy + (p.Y - cy) * g + (p.X - cx) * tilt);
            }
            for (int n = 0; n < near.Length; n++)
            {
                var (d, row, j, shape, full) = near[n]; double rel = d + slide, far = Math.Abs(rel), alpha = Ease.Clamp((1.75 - far) / .6) * Ease.Lerp(1, .5, Ease.Clamp(far));
                if (alpha <= 0) continue;
                double s = full * Scale(far) / 100, a = Age(row, j);
                var m = Matrix.Identity; m.Translate(-shape.Width / 2, 34); m.Scale(s, s);
                m.Translate(across ? cx + centres[n] - camera : cx, across ? cy : cy + rel * h * .345);
                double box = d == 0 ? Ease.Out(a / .2) : 0, close = d == -1 && Near(r, k, 0) is { } c ? 1 - Ease.Clamp(Age(c.Row, c.Word) / .16) : 0;
                if (a < 0) box = close = 0;
                if (box > 0 || close > 0)
                    dc.DrawGeometry(Ink(prefs.Words ? hi : fg, d == 0 ? 1 : close), null, Shape.Bend(Shape.Box(-13, Math.Min(-84, shape.Outline.Bounds.Top - 7), (shape.Width + 26) * (d == 0 ? box : 1), Math.Max(28, shape.Outline.Bounds.Bottom + 7) - Math.Min(-84, shape.Outline.Bounds.Top - 7)), m, Glass));
                dc.DrawGeometry(Ink(Ease.Mix(fg, dark, Math.Max(box * box, close)), Math.Max(alpha, close)), null, shape.Bend(m, Glass));
                if (style.EndsWith("Visual") && a >= 0)
                {
                    double size2 = full * Scale(far) * .62, edge = Glass(new(cx + shape.Width * s / 2, cy + rel * h * .345)).X;
                    Push(Matrix.Identity, alpha); Icon(row.Words[j].Text, edge + size2 * .95 + full * .1, cy + rel * h * .345 * .96, size2, a); Pop();
                }
            }
        }

        static double Reach(Block b, int n) { var x = b.Items[n]; return x.Back ? b.Widths[x.Line] - x.X : x.X + x.Shape.Width * b.Size / 100; }

        /// <summary>A chat thread. The newest bubble grows as its words arrive and pushes the thread up.</summary>
        void Bubbles(Row r)
        {
            double size = Math.Min(fs * .78, h * .15), padX = size * .62, padY = size * .36, column = Math.Min(w - 12, Math.Max(w * .62, 420)), left = cx - column / 2;
            double bottom = h * .8, y = bottom; var row = r;
            for (int d = 0; d < 5 && row != null && y > -h * .3; d++, row = Neighbour(row, -1))
            {
                var b = Flow(row.Words, size, column * .74, 2);
                double born = Age(row.Time), wide = 0, tall = 0;
                for (int j = 0; j < b.Items.Length; j++)
                {
                    double u = d > 0 ? 1 : Ease.Spring(Age(row, j) + .06, 16, .66); if (u == 0) break;
                    double reach = 0; for (int n = 0; n <= j; n++) reach = Math.Max(reach, Reach(b, n));
                    wide += (reach - (j == 0 ? 0 : Enumerable.Range(0, j).Max(n => Reach(b, n)))) * u;
                    if (b.Items[j].Line > (j == 0 ? 0 : b.Items[j - 1].Line)) tall += b.Size * Lead * Ease.Clamp(u);
                }
                double height = b.Size * Lead + tall + padY * 2, width = wide + padX * 2, pop = Ease.Spring(born, 15, .62), room = Ease.Out(born / .4);
                if (!animate) pop = room = 1;
                y -= height * room;
                bool mine = row.Index % 2 != 0; double x = mine ? left + column - width : left;
                double top = d == 0 ? bottom - height : y, corner = Math.Min(height / 2, size * .85);
                Color fill = mine ? hi : Color.FromRgb(44, 43, 50); double light = (.3 * fill.R + .59 * fill.G + .11 * fill.B) / 255;
                double alpha = Ease.Clamp(born / .12) * Ease.Clamp((top + height * .7) / (h * .22));
                Push(Zoom(.55 + .45 * pop, mine ? x + width : x, top + height), alpha);
                double tx = mine ? x + width : x, dir = mine ? 1 : -1, by = top + height;
                var tail = new StreamGeometry(); using (var g = tail.Open())
                {
                    g.BeginFigure(new(tx - dir * corner * .1, by - corner * .9), true, true);
                    g.QuadraticBezierTo(new(tx, by - corner * .1), new(tx + dir * corner * .36, by + corner * .08), false, true);
                    g.QuadraticBezierTo(new(tx - dir * corner * .3, by + corner * .14), new(tx - dir * corner * .9, by - corner * .12), false, true);
                }
                var shape = new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(new Rect(x, top, width, height), corner, corner), tail); shape.Freeze();
                dc.DrawGeometry(Ink(fill, 1), null, shape);
                Color ink = light > .55 ? dark : Colors.White;
                foreach (var item in b.Items)
                {
                    double a = d > 0 ? 99 : Age(row, item.Word); if (a < 0) break;
                    double u = Ease.Spring(a), line = top + padY + b.Size * Lead * (item.Line + .5) + b.Size * .335;
                    Word(item.Shape, item.Back ? x + width - padX - Reach(b, item.Word) : x + padX + item.X, line + (1 - u) * b.Size * .55, b.Size, ink, Ease.Clamp(a / .14), .5 + .5 * u, (1 - Ease.Clamp(a / .2)) * b.Size * .16);
                }
                Pop();
                y -= size * .42 * room;
            }
        }

        /// <summary>Short phrases glide through the centre with a symbol above.</summary>
        void Phrases(Row r, int k)
        {
            int groups = (int)Math.Ceiling(r.Words.Length / 4.0), per = (int)Math.Ceiling(r.Words.Length / (double)groups), g = k / per;
            double born = Age(r, g * per), size = Math.Min(fs * 1.5, h * .32), inner = w * .9;
            void Phrase(int n, double leave)
            {
                var words = r.Words.Skip(n * per).Take(per).ToArray(); var b = Flow(words, size, inner, 2);
                string symbol = words.Select(x => x.Text).FirstOrDefault(x => Symbol(x) != "") ?? ""; int at = Array.FindIndex(words, x => x.Text == symbol);
                double lower = at >= 0 ? size * .42 : 0;
                Push(Move(0, -size * .7 * leave * leave), Math.Pow(1 - leave, 1.5));
                if (at >= 0) Icon(symbol, cx, cy - b.Lines * b.Size * Lead / 2 - size * .12, size * .72, Age(r, n * per + at));
                Text(r, b, cx - inner / 2, inner, .5, cy + lower, Way.Arrive, 1, n * per);
                Pop();
            }
            if (g > 0 && born < .32) Phrase(g - 1, born / .32);
            Phrase(g, 0);
        }

        /// <summary>The line is typed at a steady pace inside each word and the cursor slides between letters.</summary>
        void Code(Row r, int k, double age)
        {
            double size = Math.Min(fs * .92, h * .2), pad = Math.Max(10, w * .06), prompt = size * 1.1, room = w - pad * 2 - prompt - size, slide = Ease.Settle(Age(r.Time), 9);
            var b = Flow(r.Words, size, room, h > 200 ? 2 : 1); var red = Color.FromRgb(255, 77, 77);
            double left = pad + prompt, spread = (b.Lines - 1) * b.Size * Lead / 2, caret = Baseline(b, 0, cy);
            var back = Neighbour(r, -1); var next = Neighbour(r, 1);
            void Quiet(string s, double at, double alpha) { while (s.Length > 12 && Shape.Of(s, face).Width * size * .45 / 100 > room) s = s[..^7].TrimEnd() + "…"; var g = Shape.Of(s, face); double z = Math.Min(size * .62, room / g.Width * 100); Word(g, left, at + z * .335, z, muted, alpha); }
            if (back != null) Quiet("// " + string.Concat(back.Words.Select(x => x.Text)).Trim(), cy - (h * .27 + spread) * (1 - slide), .55 * Ease.Clamp(1.3 - slide * 1.6));
            if (back != null && slide > .02 && Neighbour(back, -1) is { } older) Quiet("// " + string.Concat(older.Words.Select(x => x.Text)).Trim(), cy - (h * .27 + spread) * (2 - slide), .55 * slide);
            if (next != null) Quiet(string.Concat(next.Words.Select(x => x.Text)).Trim(), cy + h * .27 + spread + slide * h * .1, .3 * (1 - slide));
            Word(Shape.Of(">", face), pad, caret, b.Size, red, .9);
            double cursor = left;
            foreach (var item in b.Items)
            {
                double a = Age(r, item.Word); if (a < 0) break;
                var letters = item.Shape.Letters; double typed = Ease.Clamp(a / (Length(r, item.Word) * .62)) * letters.Length;
                Color c = Ease.Mix(hi, fg, prefs.Words ? Ease.InOut((a - Length(r, item.Word)) / .4) : 1);
                // A finished word is one shape. Only the word being typed needs its letters drawn apart.
                bool whole = typed >= letters.Length && (typed - letters.Length + 1) * 1.6 >= 1 && a > Length(r, item.Word) * .62 + .05;
                if (whole) Word(item.Shape, left + item.X, Baseline(b, item.Line, cy), b.Size, c, 1);
                else for (int n = 0; n < letters.Length && n < typed; n++)
                {
                    var m = Matrix.Identity; m.Translate(letters[n].X, 0); m.Scale(b.Size / 100, b.Size / 100); m.Translate(left + item.X, Baseline(b, item.Line, cy));
                    Put(letters[n].Outline, m, Ink(c, Ease.Clamp((typed - n) * 1.6)));
                }
                caret = Baseline(b, item.Line, cy); double run = item.Shape.Width * b.Size / 100, part2 = typed / letters.Length;
                cursor = left + item.X + run * (item.Back ? 1 - part2 : part2) - (item.Back ? b.Size * .7 : 0);
            }
            double blink = !animate || part(k) ? 1 : .15 + .85 * Ease.InOut(.5 + 1.4 * Math.Sin(t * 6.2));
            Box(cursor + b.Size * .1, caret - b.Size * .795, b.Size * .5, b.Size * .98, b.Size * .06, red, blink);
            if (style.EndsWith("Visual")) Icon(r.Words[k].Text, w - pad - size * .1, cy - h * .27, size * 1.1, age);
            bool part(int n) => age >= 0 && age < Length(r, n) * .62;
        }

        /// <summary>One word fills the stage, landing from in front of the glass.</summary>
        void Bang(Row r, int k, double age, bool leaving)
        {
            bool visual = style.EndsWith("Visual") && Symbol(r.Words[k].Text) != ""; double max = Math.Min(h * .46, fs * 2.6), middle = visual ? h * .5 : h * .43;
            void Big(int j, double a, double leave)
            {
                var s = Shape.Of(r.Words[j].Text.Trim().ToUpperInvariant(), heavy); double z = Math.Min(max, w * .92 / Math.Max(1, s.Width) * 100), land = Ease.Spring(a, 21, .62);
                Word(s, cx - s.Width * z / 200, middle + z * .34, z, prefs.Words ? hi : fg, Ease.Clamp(a / .06) * (1 - leave), Ease.Lerp(1.55, 1, land) - leave * .14, (1 - Ease.Clamp(a / .15)) * z * .13 + leave * z * .07);
            }
            if (age < 0) return;
            double glow = Math.Exp(-5 * age) * .2;
            if (glow > .01)
            {
                var halo = new RadialGradientBrush(Ink(hi, glow).Color, Ink(hi, 0).Color); halo.Freeze(); dc.DrawEllipse(halo, null, new(cx, middle), w * .42, h * .5);
            }
            if (k > 0 && age < .13) Big(k - 1, 99, age / .13);
            Big(k, age, 0);
            if (visual) Icon(r.Words[k].Text, cx, h * .15, Math.Min(max * .45, h * .2), age);
            var small = Flow(r.Words, Math.Min(fs * .46, h * .11), w * .9, 1); Enter(r, leaving, () => Text(r, small, w * .05, w * .9, .5, h * .87, Way.Light, .8));
        }

        /// <summary>Three reels. A word drops into its window and rolls the previous one out.</summary>
        void Reels(Row r, int k)
        {
            double icon = w * .13, gap = w * .014, reel = (w * .94 - icon - gap * 3) / 3, high = Math.Min(h * .62, fs * 2.5), top = cy - high / 2, left = w * .03;
            int start = k / 3 * 3;
            int marked = Array.FindLastIndex(r.Words, k, k + 1, x => Symbol(x.Text) != "");
            Box(left, top, icon, high, high * .2, fg, .07);
            if (marked >= 0) Icon(r.Words[marked].Text, left + icon / 2, cy, Math.Min(icon * .5, high * .42), Age(r, marked));
            for (int j = 0; j < 3; j++)
            {
                double x = left + icon + gap + j * (reel + gap); int n = start + j; double a = n < r.Words.Length ? Age(r, n) : -1;
                bool hot = n == k && a >= 0; double glow = a < 0 ? 0 : Ease.Out(a / .15) * (1 - Ease.InOut((a - Length(r, Math.Min(n, r.Words.Length - 1))) / .4));
                Box(x, top, reel, high, high * .2, Ease.Mix(fg, hi, glow), .08 + .1 * glow);
                dc.PushClip(new RectangleGeometry(new Rect(x, top, reel, high), high * .2, high * .2));
                double drop = a < 0 ? 0 : Ease.Spring(a, 16, .6);
                void Face(Row from, int i, double y, Color c, double alpha)
                {
                    var s = Shape.Of(from.Words[i].Text.Trim(), face); double z = Math.Min(Math.Min(fs * 1.15, high * .5), reel * .84 / Math.Max(1, s.Width) * 100);
                    Word(s, x + (reel - s.Width * z / 100) / 2, cy + y + z * .335, z, c, alpha);
                }
                var before = n - 3 >= 0 ? r : Neighbour(r, -1); int shown = n - 3;
                if (before != null && before != r) { shown = before.Words.Length - 1; while (shown >= 0 && shown % 3 != j) shown--; }
                if (before != null && shown >= 0 && drop < 1) Face(before, shown, drop * high, fg, a < 0 ? .3 : .3 * (1 - Ease.Clamp(drop)));
                if (a >= 0) Face(r, n, (drop - 1) * high, prefs.Words ? Ease.Mix(fg, hi, glow) : fg, 1);
                dc.Pop();
            }
        }

        /// <summary>A line draws itself from word to word and each arrival lights a node.</summary>
        void Path(Row r, int k, double age, bool leaving)
        {
            int count = Math.Min(r.Words.Length, 40); bool web = style == "Web", tree = style == "Branches"; double unit = Math.Clamp(h / 160, .7, 2.2);
            var nodes = Enumerable.Range(0, count).Select(j =>
            {
                double u = (j + .5) / count, seed = Math.Sin((j + 1) * 12.9898 + r.Index * 4.1) * 43758.5453; seed -= Math.Floor(seed);
                if (web) return new Point(cx + w * .44 * Math.Cos(u * Math.Tau - Math.PI / 2 + Math.Sin(t * .15) * .06), cy + h * .45 * Math.Sin(u * Math.Tau - Math.PI / 2 + Math.Sin(t * .15) * .06));
                return new Point(w * (.05 + .9 * u), h * (tree ? .34 + .09 * Math.Sin(j * 1.9 + r.Index) : .13 + .36 * seed) + Math.Sin(t * .7 + j * 1.3) * h * .012);
            }).ToArray();
            double Grow(int j) => leaving ? 1 : Ease.Out(Age(r, j) / .34);
            Point Hub(int j) { var v = nodes[j] - new Point(cx, cy); return new Point(cx, cy) + v * .84; }
            for (int j = 0; j < count; j++)
            {
                double g = Grow(j), a = Age(r, j), hot = a < 0 ? 0 : 1 - Ease.InOut((a - Length(r, j)) / .6);
                Color c = Ease.Mix(fg, hi, .35 + .65 * hot);
                dc.DrawEllipse(Ink(muted, .32 * (1 - g)), null, nodes[j], 1.7 * unit, 1.7 * unit);
                if (g <= 0) continue;
                if (web)
                {
                    dc.DrawLine(Line(c, .5 + .4 * hot, 1.1 * unit), Hub(j), Hub(j) + (nodes[j] - Hub(j)) * g);
                    if (j > 0) foreach (double ring in new[] { 0, .5, 1 })
                    {
                        Point from = Hub(j - 1) + (nodes[j - 1] - Hub(j - 1)) * ring, to = Hub(j) + (nodes[j] - Hub(j)) * ring, mid = from + (to - from) / 2, sag = mid + (new Point(cx, cy) - mid) * .06;
                        Curve(from, sag, sag, to, g, Line(c, .28 + .3 * hot, .9 * unit));
                    }
                    if (j == count - 1 && count > 2) foreach (double ring in new[] { 0, .5, 1 })
                        dc.DrawLine(Line(c, .28, .9 * unit), Hub(j) + (nodes[j] - Hub(j)) * ring, Hub(j) + (nodes[j] - Hub(j)) * ring + (Hub(0) + (nodes[0] - Hub(0)) * ring - (Hub(j) + (nodes[j] - Hub(j)) * ring)) * g);
                }
                else if (tree)
                {
                    var from = j == 0 ? new Point(0, nodes[0].Y) : nodes[j - 1]; double bend = (nodes[j].X - from.X) * .5;
                    Curve(from, new(from.X + bend, from.Y), new(nodes[j].X - bend, nodes[j].Y), nodes[j], g, Line(c, .85, 2 * unit));
                    double up = j % 2 == 0 ? -1 : 1, twig = leaving ? 1 : Ease.Out((a - .12) / .5), reach = h * .13; var tip = nodes[j] + new Vector(reach * .7, up * reach);
                    if (twig > 0) { Curve(nodes[j], nodes[j] + new Vector(reach * .5, 0), tip + new Vector(-reach * .1, -up * reach * .5), tip, twig, Line(c, .6, 1.3 * unit)); if (twig > .8) dc.DrawEllipse(Ink(hi, .8), null, tip, 2.2 * unit * (twig - .8) * 5, 2.2 * unit * (twig - .8) * 5); }
                }
                else if (j > 0) dc.DrawLine(Line(c, .55, 1.1 * unit), nodes[j - 1], nodes[j - 1] + (nodes[j] - nodes[j - 1]) * g);
                double pop = leaving || !animate ? 1 : Ease.Spring(a - (j > 0 ? .14 : 0), 18, .45), dot = 3 * unit * pop;
                if (hot > 0 && pop > 0) { var halo = new RadialGradientBrush(Ink(hi, .55 * hot).Color, Ink(hi, 0).Color); halo.Freeze(); dc.DrawEllipse(halo, null, nodes[j], dot * 5, dot * 5); }
                if (pop > 0) dc.DrawEllipse(Ink(c, 1), null, nodes[j], dot * (1 + .5 * hot), dot * (1 + .5 * hot));
            }
            if (web) Text(r, Flow(r.Words, fs, w * .5, 3), cx - w * .25, w * .5, .5, cy, Way.Arrive);
            else Text(r, Flow(r.Words, fs, w * .92, 2), w * .04, w * .92, .5, h * .74, Way.Arrive);
        }
        /// <summary>Draws the first part of a cubic curve.</summary>
        void Curve(Point a, Point b, Point c, Point d, double g, Pen pen)
        {
            static Point Mid(Point p, Point q, double u) => p + (q - p) * u;
            Point ab = Mid(a, b, g), bc = Mid(b, c, g), cd = Mid(c, d, g), abc = Mid(ab, bc, g), bcd = Mid(bc, cd, g);
            var s = new StreamGeometry(); using (var o = s.Open()) { o.BeginFigure(a, false, false); o.BezierTo(ab, abc, Mid(abc, bcd, g), true, true); }
            s.Freeze(); dc.DrawGeometry(null, pen, s);
        }

        void Stamp((Color Color, double Alpha) dot, Point p, double r)
        {
            var at = place.Transform(p); view.Dots!.Dot(at.X, at.Y, r * place.M11, dot.Color, dot.Alpha * fade);
        }

        /// <summary>Dots leave a spinning record or rose and snap into the word being sung. They part around the pointer.</summary>
        void Particles(Row r, int k, double age, bool leaving)
        {
            bool rose = style == "Magnetic Rose";
            Point cursor = new(-1e4, -1e4);
            if (view.Overlay || view.Wall) { var pt = System.Windows.Forms.Cursor.Position; cursor = view.PointFromScreen(new Point(pt.X, pt.Y)); }
            else if (view.IsMouseOver) cursor = Mouse.GetPosition(view);
            double radius = Math.Min(h * .43, w * .17), hubX = w * .2, reach = Math.Max(34, h * .22), grain = Math.Clamp(h / 230, .55, 1.6), spin = t * .5;
            Point Away(Point p)
            {
                var v = p - cursor; double d = v.Length; if (d >= reach || d < .01) return p;
                double push = 1 - d / reach; return p + v / d * push * push * reach * .6;
            }
            Point Home(int j, int of)
            {
                double turn = j * 2.399963 + spin, far = Math.Sqrt((j + .5) / of);
                if (rose)
                {
                    double sway = Math.Sin(t * .8) * .08, petal = .34 + .66 * Math.Pow(Math.Abs(Math.Cos(2.5 * (turn - spin * .7))), .7);
                    return new(hubX + radius * far * petal * Math.Cos(turn) + sway * radius, cy + radius * far * petal * Math.Sin(turn));
                }
                far = .2 + .8 * Math.Round(far * 13) / 13; // grooves
                return new(hubX + radius * far * Math.Cos(turn), cy + radius * far * Math.Sin(turn));
            }
            var a1 = (fg, .9); var a2 = (hi, 1.0); var a3 = (hi, .55); int total = tile ? 240 : 460;
            for (int j = 0; j < total && !leaving; j++)
            {
                double dot = grain * (1.15 + .4 * Math.Sin(j * 1.7 + t * 2.2));
                Stamp(j % 3 == 0 ? a1 : j % 3 == 1 ? a2 : a3, Away(Home(j, total)), dot);
            }
            if (!rose && !leaving) dc.DrawEllipse(Ink(hi, 1), null, Away(new(hubX, cy)), radius * .09, radius * .09);
            double left = w * .42, room = w * .55, size = Math.Min(fs * 1.9, h * .46), middle = cy - h * .07;
            void Swarm(int j, double a, double leave)
            {
                var s = Shape.Of(r.Words[j].Text.Trim(), heavy); double z = Math.Min(size, room / Math.Max(1, s.Width) * 100), k2 = z / 100, x = left + (room - s.Width * k2) / 2, y = middle + z * .34;
                var dots = s.Dots(); double step = z / 100 * (dots.Length > 0 ? Math.Sqrt(s.Outline.Bounds.Width * s.Outline.Bounds.Height * .42 / dots.Length) : 1);
                var brush = (prefs.Words ? hi : fg, 1 - leave);
                for (int n = 0; n < dots.Length; n++)
                {
                    double seed = n * .618034 % 1, u = Ease.Out((a - seed * .12) / .4); if (u <= 0) continue;
                    var goal = new Point(x + dots[n].X * k2, y + dots[n].Y * k2 - leave * leave * h * .1 * seed);
                    var from = Home((int)(n * 7919L % total), total); var p = from + (goal - from) * u; p.Y -= Math.Sin(u * Math.PI) * h * .1 * (seed - .5);
                    double dot = Ease.Lerp(grain, step * .56, u); Stamp(brush, Away(p), dot);
                }
            }
            if (k > 0 && age < .2 && !leaving) Swarm(k - 1, 99, Ease.Clamp(age / .2));
            if (age >= 0) Swarm(k, age, 0);
            Enter(r, leaving, () => Text(r, Flow(r.Words, Math.Min(fs * .5, h * .12), room, 2), left, room, .5, h * .84, Way.Light, .85));
        }
    }
}
