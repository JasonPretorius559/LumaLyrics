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
    static readonly Cue[] Samples = Parse("[00:00]A little light across the room\n[00:04]Watch the words move with the beat\n[00:08]Keep the music close\n[00:12]Let the morning find us here");
    static readonly Stopwatch motion = Stopwatch.StartNew();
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

    double drift, driftAt;
    /// <summary>Time for waves and sway. It stands still while the music does.</summary>
    double Drift(double wall)
    {
        double gap = wall - driftAt; driftAt = wall; if (Moving) drift += Math.Clamp(gap, 0, .1); return drift;
    }

    internal void Paint(LyricView view, Layer dc)
    {
        // A card under the pointer plays along with the song when there is one.
        bool tile = view.Tile != null, demo = tile && !(view.Live && playing && cues.Length > 0) || view.Sample && cues.Length == 0;
        var rows = demo ? Samples : cues;
        if (rows.Length == 0) return;
        double wall = frozen ?? motion.Elapsed.TotalSeconds;
        double now = demo && tile && !view.Live ? 9.75 : demo ? frozen ?? (wall + 20 + shift) % 16 : (frozen ?? (clock.IsRunning || desktop ? LiveTime() : seconds)) + shift + Early;
        int i = Array.FindLastIndex(rows, c => c.Time <= now);
        var score = new Score(this, view, dc, rows, demo ? 16 : duration, now, wall);
        if (!tile && !demo) Prepare(rows, i + 1, score);
        if (i >= 0) score.Draw(i);
        score.Wait(i);
    }

    readonly Dictionary<(double, double, Typeface), double> even = new(); Cue[]? evenFor;
    /// <summary>One size at which every line of the song fits a card. Worked out once per song: a real one has far more lines than the demo, and pauses between them without any words.</summary>
    double Even(Cue[] rows, double size, double inner, Typeface face, Func<Word[], double> fits)
    {
        if (evenFor != rows || even.Count > 40) { evenFor = rows; even.Clear(); }
        if (even.TryGetValue((size, inner, face), out double known)) return known;
        return even[(size, inner, face)] = rows.Select(x => Timings(x, x.Time + 4)).Where(x => x.Length > 0).Select(fits).DefaultIfEmpty(size).Min();
    }

    (Cue[]? Rows, int Line, string Style, string Font, string Theme) prepared;
    /// <summary>Shapes the words of the next line between frames, so none of them holds up the frame it is first sung in.</summary>
    void Prepare(Cue[] rows, int line, Score score)
    {
        var now = (rows, line, prefs.Style, prefs.Font, prefs.Theme); if (now == prepared) return; prepared = now;
        foreach (int n in new[] { line, line + 1 })
            if (RowAt(rows, n, duration) is { } row) foreach (var word in row.Words) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { if (prepared == now) score.Ready(word.Text.Trim()); });
    }

    enum Way { Light, Arrive, Gather }

    sealed partial class Score
    {
        readonly Player host; readonly LyricView view; readonly Layer dc; readonly Preferences prefs;
        readonly Cue[] rows; readonly double songEnd, now, t, w, h, cx, cy, fs, align;
        readonly string style; readonly bool tile, animate, compact, metal; readonly Look kind;
        readonly Color fg, hi, muted, second;
        readonly Typeface face, heavy;
        static readonly Color dark = Color.FromRgb(16, 13, 18);
        readonly Stack<(Matrix, double)> saved = new();
        Matrix place = Matrix.Identity; double fade = 1;

        public Score(Player host, LyricView view, Layer dc, Cue[] rows, double songEnd, double now, double wall)
        {
            this.host = host; this.view = view; this.dc = dc; this.rows = rows; this.songEnd = songEnd; this.now = now; prefs = host.prefs;
            w = view.ActualWidth; h = view.ActualHeight; cx = w / 2; cy = h / 2;
            tile = view.Tile != null; style = view.Tile ?? prefs.Style; compact = !tile && h < 110;
            animate = prefs.Motion && SystemParameters.ClientAreaAnimation;
            t = !animate ? 0 : tile || host.frozen != null ? wall : host.Drift(wall); align = prefs.Align / 2.0;
            fs = tile ? Math.Min(27, w * .095) : Math.Min(prefs.Size * (view.Sample ? Math.Clamp(w / 605, 1.1, 2.25) : view.Wall ? Math.Clamp(w / 720, 1, 3.4) : 1), h * (compact ? .57 : .30));
            var theme = view.Skin != null ? ThemeOf(view.Skin) : worn; kind = view.Skin != null ? Dress(Plain.First(x => x.Name == style), theme) : LookOf(style); second = Lift(Player.Shade(kind.Field[1]), theme.Light ? 0 : .3);
            if (tile) { fg = Hue(kind.Ink); hi = Hue(kind.Lit); muted = Hue(kind.Rest); }
            else { var (a, b, c) = host.Inks(); fg = ((SolidColorBrush)a).Color; hi = ((SolidColorBrush)b).Color; muted = ((SolidColorBrush)c).Color; bool cover = prefs.Auto && host.art != null;
                if (!worn.Classic)
                {
                    // Colours picked by hand win over the theme's.
                    if (prefs.Text == "#FFFFFF") fg = Hue(kind.Ink); if (prefs.Secondary == "#D3DDE1") muted = Hue(kind.Rest); if (prefs.Accent == "#FFFFFF" && !cover) hi = Hue(kind.Lit);
                    bool paper = worn.Light && host.OnSky(view); if (paper && cover) hi = Sink(hi, .45); if (!paper) { fg = Lift(fg, .72); hi = Lift(hi, .42); muted = Lift(muted, .5); }
                }
            }
            string named = tile || prefs.Font == "Auto" ? kind.Face : prefs.Font; bool painted = Shape.Painted(named); metal = kind.Finish == "Chrome"; if (painted) fs *= Shape.Fit(named); var font = Shape.Named(named == "Mono" ? "Inter" : named);
            var slant = prefs.Italic && !painted ? FontStyles.Italic : FontStyles.Normal;
            face = new(font, slant, painted ? FontWeights.Normal : prefs.Bold ? FontWeights.Bold : FontWeights.Medium, FontStretches.Normal);
            heavy = new(font, slant, painted ? FontWeights.Normal : FontWeights.ExtraBold, FontStretches.Normal);
        }
        /// <summary>Makes and measures a word in the lettering of this look.</summary>
        internal void Ready(string word)
        {
            if (style == "Flash") word = word.ToUpperInvariant();
            foreach (var type in new[] { face, heavy }) { var s = Shape.Of(word, type); _ = s.Bounds; if (style is "Tag") Spray(s); else if (style is "Embers" or "Vinyl" or "Rose") s.Dots(); }
        }
        Color Hue(string hex) => ((SolidColorBrush)host.Brush(hex)).Color;
        static double Light(Color c) => (.3 * c.R + .59 * c.G + .11 * c.B) / 255;
        /// <summary>Whichever of near-black and white reads better on a colour.</summary>
        static Color On(Color c) => Light(c) > .55 ? dark : Colors.White;
        static double Seed(double x) { x = Math.Sin(x * 12.9898) * 43758.5453; return x - Math.Floor(x); }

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
            if (alpha * fade <= .004) return; var at = At(s, x, baseline, size, scale); if (blur <= .6) Behind(s, at, size, c, alpha); Put(s.Outline, at, blur > .6 ? Ink(c, alpha) : Finish(c, alpha, size), blur);
        }
        /// <summary>What a finish lays under the letters: a glow, a hard shadow or a second print that is a little off.</summary>
        void Behind(Shape s, Matrix at, double size, Color c, double alpha)
        {
            if (kind.Finish is not ("Neon" or "Pop" or "Riso" or "Glitch" or "Echo") || alpha * fade < .45 || size < 18 || host.quality > 1) return;
            void Again(double x, double y, Color shade, double a) { var m = at; m.Translate(x * size, y * size); dc.PushTransform(new MatrixTransform(m)); dc.DrawGeometry(Ink(shade, a * alpha), null, s.Outline); dc.Pop(); }
            switch (kind.Finish)
            {
                case "Neon": dc.PushTransform(new MatrixTransform(at)); dc.DrawGeometry(null, Line(c, .1 * alpha, 17), s.Outline); dc.DrawGeometry(null, Line(c, .2 * alpha, 7), s.Outline); dc.Pop(); break;
                case "Pop": Again(.05, .055, Light(c) > .35 ? dark : Light(fg) > .5 ? dark : Colors.White, 1); break;
                case "Riso": Again(.028, .02, c == fg ? hi : fg, .5); break;
                case "Glitch": double off = c == fg ? .014 : .04; Again(-off, 0, Color.FromRgb(255, 20, 90), .8); Again(off, off * .3, Color.FromRgb(0, 220, 255), .8); break;
                case "Echo": Again(.1, .1, Ease.Mix(hi, second, .8), .75); Again(.05, .05, Ease.Mix(hi, dark, .35), 1); break;
            }
        }
        void Box(double x, double y, double width, double height, double radius, Color c, double alpha)
        {
            if (width > 0 && height > 0) dc.DrawRoundedRectangle(Ink(c, alpha), null, new Rect(x, y, width, height), Math.Min(radius, height / 2), Math.Min(radius, height / 2));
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
                    default:
                        // Letters start apart and out of focus, then close up into the word.
                        double q = a > 1.2 ? 1 : Ease.Out((a + .12) / .6); var set = item.Shape.Letters; if (q <= 0) break;
                        if (q > .995) { Word(item.Shape, x, y, size, sung, 1); break; }
                        for (int n = 0; n < set.Length; n++)
                        {
                            var m = Matrix.Identity; m.Translate(set[n].X + (n - (set.Length - 1) / 2.0) * 24 * (1 - q), 0); m.Scale(size / 100, size / 100); m.Translate(x, y);
                            Put(set[n].Outline, m, Ink(sung, Ease.Clamp(q * 1.15)), (1 - q) * size * .26);
                        }
                        break;
                }
            }
        }

        static Brush? shade;
        static Brush Pool() { var b = new RadialGradientBrush(Color.FromArgb(120, 0, 0, 0), Colors.Transparent); b.GradientStops.Insert(1, new(Color.FromArgb(84, 0, 0, 0), .5)); b.Freeze(); return b; }

        // ---- scenes --------------------------------------------------------------------------------------------
        public void Draw(int i)
        {
            bool dots = !compact && style is ("Embers" or "Vinyl" or "Rose");
            if (dots) (view.Dots ??= new()).Begin(w, h, VisualTreeHelper.GetDpi(view).DpiScaleX * (host.quality > 1 ? .6 : 1)); else view.Dots = null;
            bool code = style == "Code", page = code && !compact; // the editor brings its own background
            if (page) { }
            else if (prefs.Shadow && !view.Sample && !tile && (worn.Classic || !host.OnSky(view))) Box(0, 0, w, h, 18, Colors.Black, .36);
            else if (view.Overlay)
            {
                // A feathered pool of shade keeps the type readable on bright windows without a visible box.
                dc.DrawRectangle(shade ??= Pool(), null, new Rect(0, 0, w, h));
            }
            var row = Get(i);
            // These handle the change of line themselves; the rest hand over with a short fade.
            bool rolls = !compact && (style is "Verse" or "Thread" or "Tide" or "Skyline" or "Departures" or "Poster" or "Marquee" or "Code" or "Fisheye" or "Warp" or "Lens" or "Fishbowl" or "Slots" || style is "Lines" or "Haze" && prefs.Context);
            double since = now - rows[i].Time;
            if (animate && (!rolls || row == null) && since < .22 && Get(i - 1) is { } gone)
            {
                double u = since / .22;
                Push(Move(0, -fs * .6 * Ease.Out(u)), Math.Pow(1 - u, 1.8)); Scene(gone, true); Pop();
            }
            if (row != null) Scene(row, false);
            else if (page) Break(i);
            if (dots) view.Dots!.Draw(dc);
        }

        /// <summary>Three dots fill during an intro or a break, so the screen shows when the singing starts.</summary>
        public void Wait(int i)
        {
            if (style == "Code" && !compact) { if (i < 0) Break(i); return; }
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
            if (style == "Code") { Code(r); return; }
            if (compact) { Enter(r, leaving, () => Text(r, Flow(r.Words, fs, w - 10, 1), 5, w - 10, align, cy, Way.Light)); return; }
            int k = Current(r); double age = Age(r, k), part = Ease.Clamp(age / Length(r, k));
            double pad = Math.Max(6, w * .03), inner = w - pad * 2;
            switch (style)
            {
                case "Sigil": Sigil(r, leaving); break;
                case "Tag": Tag(r, leaving); break;
                case "Thread": Bubbles(r); break;
                case "Verse": Roll(r, h * .2, 2, .62, Math.Min(fs, h * .17), 1, Way.Light); break;
                case "Sweep":
                    var line = Flow(r.Words, Math.Min(fs * 1.25, h * .3), inner, 2);
                    double track = Math.Min(inner, Math.Max(80, line.Width)), left = pad + (inner - track) * align, thick = Math.Max(4, fs * .11), done = Ease.Clamp((k + part) / r.Words.Length);
                    double bar = cy - h * .03 + line.Lines * line.Size * Lead / 2 + fs * .3;
                    Enter(r, leaving, () =>
                    {
                        Text(r, line, pad, inner, align, cy - h * .03, Way.Light);
                        Box(left, bar, track, thick, thick, fg, .16); Box(left, bar, Math.Max(thick, track * done), thick, thick, hi, 1);
                    });
                    break;
                case "Tide": Tide(r); break;
                case "Skyline": Towers(r, k, age); break;
                case "Departures": Board(r); break;
                case "Labels": Tape(r); break;
                case "Poster": Poster(r, k); break;
                case "Marquee": Strip(r, k); break;
                case "Embers": Burn(r, leaving); break;
                case "Fisheye": Lens(r, k, false); break;
                case "Warp": Lens(r, k, true); break;
                case "Lens": Bowl(r, k, false); break;
                case "Fishbowl": Bowl(r, k, true); break;
                case "Slots": Slots(r, k); break;
                case "Vinyl" or "Rose": Dust(r, k, age, leaving); break;
                case "Constellation" or "Branches" or "Web": Figure(r, leaving); break;
                case "Flash": Flash(r, k, age, leaving); break;
                case "Moments": Moments(r, k); break;
                case "Haze" when !prefs.Context: Text(r, Flow(r.Words, fs * 1.15, inner, 3), pad, inner, align, cy, Way.Gather); break;
                case "Haze": Roll(r, h * .34, 1, .5, fs * 1.1, 2, Way.Gather); break;
                case "Lines" when prefs.Context: Roll(r, h * .33, 1, .5, fs * 1.05, 2, Way.Light); break;
                default: Enter(r, leaving, () => Text(r, Flow(r.Words, fs, inner, 2), pad, inner, align, cy, Way.Light)); break;
            }
        }

        /// <summary>A column of lines that glides up as each new line begins.</summary>
        void Roll(Row r, double spacing, int reach, double small, double size, int lines, Way way)
        {
            double pad = Math.Max(6, w * .05), inner = w - pad * 2, slide = 0;
            if (tile && lines == 1) size = host.Even(rows, size, inner, face, x => Flow(x, size, inner, 1).Size);
            for (var (x, n) = ((Row?)r, 0); x != null && n < 4; x = Neighbour(x, -1), n++) slide += Ease.Settle(Age(x.Time), 8);
            for (int d = -reach - 1; d <= reach + 1; d++)
            {
                var row = r; for (int n = 0; n < Math.Abs(d) && row != null; n++) row = Neighbour(row, Math.Sign(d));
                if (row == null || way != Way.Light && d > 0) continue;
                double rel = d + slide, far = Math.Abs(rel), focus = way != Way.Light && d == 0 ? 1 : Ease.InOut(1 - far), alpha = Ease.Clamp((reach + .75 - far) / .75);
                if (alpha <= 0) continue;
                double middle = cy + rel * spacing + (way == Way.Gather ? h * .08 : 0);
                var block = Flow(row.Words, size, inner, lines);
                // A line that wraps is set smaller, so it never runs into its neighbours.
                if (block.Lines > 1 && block.Size > spacing / 1.75) block = Flow(row.Words, spacing / 1.75, inner, lines);
                Push(Zoom(Ease.Lerp(small, 1, focus), pad + inner * align, middle), alpha);
                if (way == Way.Gather && d < 0) Text(row, block, pad, inner, align, middle, Way.Light, focus);
                else Text(row, block, pad, inner, align, middle, way, focus);
                Pop();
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
                double top = d == 0 ? bottom - height : y, corner = kind.Round ? Math.Min(height / 2, size * .7) : size * .12;
                Color fill = mine ? hi : Light(fg) < .5 ? Color.FromRgb(223, 223, 228) : Color.FromRgb(38, 40, 48);
                double alpha = Ease.Clamp(born / .12) * Ease.Clamp((top + height * .7) / (h * .22));
                Push(Zoom(.55 + .45 * pop, mine ? x + width : x, top + height), alpha);
                dc.DrawRoundedRectangle(Ink(fill, 1), null, new Rect(x, top, width, height), corner, corner);
                Color ink = On(fill);
                foreach (var item in b.Items)
                {
                    double a = d > 0 ? 99 : Age(row, item.Word); if (a < 0) break;
                    double u = Ease.Spring(a), line = top + padY + b.Size * Lead * (item.Line + .5) + b.Size * .335;
                    Word(item.Shape, item.Back ? x + width - padX - Reach(b, item.Word) : x + padX + item.X, line + (1 - u) * b.Size * .55, b.Size, ink, Ease.Clamp(a / .14), .5 + .5 * u, (1 - Ease.Clamp(a / .2)) * b.Size * .16);
                }
                // The other side reacts to the first word that has an emoji.
                int struck = Array.FindIndex(row.Words, x => Marked(x.Text)); if (struck >= 0) Icon(row.Words[struck].Text, mine ? x : x + width, top + size * .06, size * .92, d > 0 && !animate ? 99 : Age(row, struck) - .25);
                Pop();
                y -= size * .42 * room;
            }
        }

        /// <summary>Words surface through a moving waterline, and the last line sinks back under it.</summary>
        void Tide(Row r)
        {
            // Behind the icons and in the window the water carries on to the edges. Elsewhere it fades out.
            bool open = view.Wall; double over = open ? w : 4, floor = open ? h * 4 : h + 4;
            double level = h * .64, swell = Math.Max(1.5, h * .012), since = Age(r.Time);
            Geometry Water(double lift, double phase, bool above)
            {
                var g = new StreamGeometry(); using (var o = g.Open())
                {
                    o.BeginFigure(new(-over, above ? -h : floor), true, true); int steps = open ? 84 : 28;
                    for (int n = 0; n <= steps; n++) { double x = -over + (w + over * 2) * n / steps; o.LineTo(new(x, level + lift + swell * (Math.Sin(x / w * 9 + t * 1.3 + phase) + .6 * Math.Sin(x / w * 17 - t * .9 + phase * 2))), false, true); }
                    o.LineTo(new(w + over, above ? -h : floor), false, true);
                }
                g.Freeze(); return g;
            }
            var b = Flow(r.Words, Math.Min(fs * 1.2, h * .27), w * .88, 2); double middle = level - b.Lines * b.Size * Lead / 2 + b.Size * .06, side = align;
            dc.PushClip(Water(0, 0, true));
            if (since < .6 && Neighbour(r, -1) is { } old && old.Index == r.Index - 1)
            {
                var o = Flow(old.Words, b.Size, w * .88, 2); double u = Ease.InOut(since / .5);
                Push(Move(0, u * (o.Lines + .6) * o.Size * Lead)); Text(old, o, w * .06, w * .88, side, level - o.Lines * o.Size * Lead / 2 + o.Size * .06, Way.Light); Pop();
            }
            foreach (var item in b.Items)
            {
                double a = Age(r, item.Word) - (since < 90 ? Math.Max(0, .22 - (r.Words[item.Word].Start - r.Time)) : 0); if (a <= 0) continue;
                double u = Ease.Spring(a, 11, .62), bob = animate ? Math.Sin(t * 1.3 + item.X / w * 9) * swell * .7 : 0, y = Baseline(b, item.Line, middle);
                Word(item.Shape, w * .06 + (w * .88 - b.Widths[item.Line]) * side + item.X, y + bob + (1 - u) * (level - y + b.Size), b.Size, prefs.Words ? Ease.Mix(hi, fg, Ease.InOut((a - Length(r, item.Word)) / .5)) : fg, 1);
            }
            dc.Pop();
            Brush Fill(double alpha)
            {
                if (tile || open) return Ink(hi, alpha);
                var fading = new LinearGradientBrush(Ink(hi, alpha).Color, Ink(hi, 0).Color, new Point(0, level), new Point(0, h)) { MappingMode = BrushMappingMode.Absolute }; fading.Freeze(); return fading;
            }
            dc.DrawGeometry(Fill(tile ? .55 : .16), null, Water(swell * 2.5, 2.1, false)); dc.DrawGeometry(Fill(tile ? .75 : .2), null, Water(0, 0, false));
        }

        /// <summary>Each letter of the word stands on its own tower. The old block goes down as the next goes up.</summary>
        void Towers(Row r, int k, double age)
        {
            void Block(Row row, int j, double a, double fall)
            {
                var s = Shape.Of(row.Words[j].Text.Trim(), heavy); int count = s.Letters.Length; double z = Math.Min(fs * 1.35, h * .23), gap = z * .1;
                double Wide(int n) => Math.Max(z * .72, s.Letters[n].Width * z / 100 + z * .3);
                double all = Enumerable.Range(0, count).Sum(Wide) + gap * (count - 1), fit = Math.Min(1, w * .92 / all); z *= fit; gap *= fit;
                double x = (w - all * fit) * (tile ? .5 : align); if (align < .2 && !tile) x += w * .04; else if (align > .8 && !tile) x -= w * .04;
                for (int n = 0; n < count; n++)
                {
                    double wide = Wide(n), seed = Seed(n * 3.7 + j * 1.3 + row.Index * 5.1 + 1), up = Ease.Spring(a - n * .028, 13, .6) * (1 - Ease.InOut(fall * 1.3 - n * .3 / count)), tall = h * (.36 + .34 * seed) * up;
                    if (up <= .01) { x += wide + gap; continue; } double below = view.Wall ? h * .8 * (1 - Ease.Clamp(up)) : 0;
                    Color c = Ease.Mix(prefs.Words ? hi : fg, n % 2 == 0 ? fg : muted, new[] { 0, .75, .3 }[(n + j) % 3]); double top = h - tall + below, round = kind.Round ? Math.Min(z * .14, wide * .3) : z * .03;
                    dc.DrawRoundedRectangle(Ink(c, 1), null, new Rect(x, top, wide, tall + (view.Wall ? h * 3 : round * 2)), round, round);
                    var (outline, _, lw) = s.Letters[n]; var m = Matrix.Identity; m.Scale(z / 100, z / 100); m.Translate(x + (wide - lw * z / 100) / 2, top + z * .98);
                    Put(outline, m, Ink(On(c), 1)); x += wide + gap;
                }
            }
            if (age < .16 && Near(r, k, -1) is { } old && Age(old.Row, old.Word) < 8) Block(old.Row, old.Word, 99, Ease.Clamp(age / .16));
            if (age >= 0) Block(r, k, age - (animate ? .1 : 0), 0);
            var small = Flow(r.Words, Math.Min(fs * .5, h * .1), w * .9, 1); if (!tile) Enter(r, false, () => Text(r, small, w * .05, w * .9, align, h * .1, Way.Light, .9));
        }

        /// <summary>A station board. Every letter flaps over a few times before it settles.</summary>
        void Board(Row r)
        {
            var cells = new List<(string Glyph, int Word, int Order)[]>();
            foreach (var x in r.Words.Select((x, j) => (Text: x.Text.Trim().ToUpperInvariant(), j)))
            {
                var s = Shape.Of(x.Text, heavy);
                // Joined scripts keep the word whole on one wide flap.
                cells.Add(s.Letters.Length == x.Text.Length ? x.Text.Select((c, n) => (c.ToString(), x.j, n)).ToArray() : [(x.Text, x.j, 0)]);
            }
            int Span((string Glyph, int, int) c) => c.Glyph.Length == 1 ? 1 : Math.Max(1, (int)Math.Ceiling(Shape.Of(c.Glyph, heavy).Width / 74));
            (int Cols, List<List<(string, int, int)[]>> Rows) Wrap(int cols)
            {
                var rows = new List<List<(string, int, int)[]>> { new() }; int used = 0, most = 0;
                foreach (var word in cells) { int n = word.Sum(Span); if (used > 0 && used + 1 + n > cols) { rows.Add(new()); used = 0; } used += (used > 0 ? 1 : 0) + n; most = Math.Max(most, used); rows[^1].Add(word); }
                return (Math.Max(cols, most), rows);
            }
            // The board keeps its size from line to line, and only grows for a long word or a very long line.
            const double shape = 1.42; int lines = 3, longest = cells.Max(x => x.Sum(Span)); double cw = Math.Min(fs * 1.05, h * .9 / lines / shape / 1.08); int cols = Math.Clamp((int)(w * .95 / cw), 8, 20);
            var plan = Wrap(Math.Max(cols, longest)); while (plan.Rows.Count > lines && plan.Cols < 60) plan = Wrap(plan.Cols + 1);
            lines = Math.Max(lines, plan.Rows.Count); cw = Math.Min(cw, Math.Min(w * .95 / plan.Cols, h * .9 / lines / shape / 1.08));
            double ch = cw * shape, line = ch * 1.08, left = cx - plan.Cols * cw / 2, top = cy - lines * line / 2;
            Color flap = Color.FromRgb(20, 22, 26); double z = cw * 1.12;
            for (int y = 0; y < lines; y++)
            {
                var row = y < plan.Rows.Count ? plan.Rows[y].SelectMany((x, n) => n == 0 ? x : [("", -1, 0), .. x]).ToArray() : []; int col = 0;
                for (int n = 0; col < plan.Cols; n++)
                {
                    var c = n < row.Length ? row[n] : ("", -1, 0); int span = Math.Min(c.Item1 == "" ? 1 : Span(c), plan.Cols - col); double x = left + col * cw, wide = span * cw, at = top + y * line; col += span;
                    Box(x + cw * .04, at, wide - cw * .08, ch, cw * .13, flap, tile ? .85 : .8);
                    if (c.Item1 != "")
                    {
                        double a = Age(r, c.Item2) - Math.Min(.03, Length(r, c.Item2) * .5 / 12) * c.Item3; int turns = 3; double step = .055, turn = a / step; string glyph = c.Item1;
                        if (a > 0)
                        {
                            bool still = turn >= turns || !animate; double open = still ? 1 : Math.Abs(Math.Cos(Math.PI * (turn - Math.Floor(turn) - 1)));
                            if (!still && turn < turns - .5 && glyph.Length == 1) glyph = ((char)('A' + (int)(Seed(Math.Floor(turn + .5) + c.Item3 * 7 + c.Item2 * 3 + 1) * 26))).ToString();
                            var s = Shape.Of(glyph, face); double fit = (wide - cw * .2) / Math.Max(1, s.Width); var m = Matrix.Identity; m.Translate(-s.Width / 2, 36); m.Scale(Math.Min(z / 100, fit), (glyph.Length == 1 ? z / 100 : Math.Min(z / 100, fit)) * Math.Max(.05, open)); m.Translate(x + wide / 2, at + ch / 2);
                            Color ink = tile ? fg : Ease.Mix(fg, Colors.White, Light(fg) < .4 ? 1 : 0); Put(s.Outline, m, Ink(prefs.Words ? Ease.Mix(tile || Light(hi) > .4 ? hi : ink, ink, Ease.InOut((a - Length(r, c.Item2)) / .5)) : ink, 1));
                        }
                    }
                    Box(x + cw * .04, at + ch / 2 - ch * .012, wide - cw * .08, Math.Max(1, ch * .024), 0, Colors.Black, .75);
                }
            }
        }

        /// <summary>Every word is a strip of tape, pressed on a little crooked.</summary>
        void Tape(Row r)
        {
            double size = Math.Min(fs * 1.05, h * .24); var shapes = r.Words.Select(x => Shape.Of(x.Text.Trim(), heavy)).ToArray(); var rows = new List<(int From, int To, double Wide)>();
            for (int tries = 0; tries < 14; tries++, size *= .92)
            {
                rows.Clear(); int from = 0; double x = 0;
                for (int j = 0; j < shapes.Length; j++) { double n = shapes[j].Width * size / 100 + size * .78; if (x > 0 && x + n > w * .92) { rows.Add((from, j, x)); from = j; x = 0; } x += n; }
                rows.Add((from, shapes.Length, x)); if (rows.Count * size * 1.5 <= h * .92 && rows.Max(x => x.Wide) <= w * .98) break;
            }
            double high = size * 1.42; if (r.Words.Any(x => Backward(x.Text))) rows = rows.Select(x => x with { Wide = -x.Wide }).ToList();
            for (int y = 0; y < rows.Count; y++)
            {
                double wide = Math.Abs(rows[y].Wide), x = w * .02 + (w * .96 - wide) * align, middle = cy + (y - (rows.Count - 1) / 2.0) * size * 1.5; bool back = rows[y].Wide < 0; if (back) x += wide;
                for (int j = rows[y].From; j < rows[y].To; j++)
                {
                    double text = shapes[j].Width * size / 100, tape = text + size * .66, a = Age(r, j); if (back) x -= tape + size * .12; double mid = x + tape / 2, seed = Seed(j * 2.3 + r.Index * 7.7 + 1);
                    if (a > 0)
                    {
                        double u = Ease.Spring(a, 19, .6); var m = Matrix.Identity; double grow = Ease.Lerp(1.45, 1, u); m.ScaleAt(grow, grow, mid, middle); m.RotateAt((seed - .5) * 7 + (1 - u) * (seed > .5 ? 9 : -9), mid, middle);
                        Color c = ((j + r.Index) % 3) switch { 0 => hi, 1 => fg, _ => tile ? muted : Ease.Mix(hi, dark, .62) }; if (c == hi && Math.Abs(Light(hi) - Light(fg)) < .06 && !tile) c = Ease.Mix(hi, muted, .55);
                        Push(m, Ease.Clamp(a / .09)); Box(x, middle - high / 2 + size * .05, tape, high, size * (kind.Round ? .1 : .02), Colors.Black, .16); Box(x, middle - high / 2, tape, high, size * (kind.Round ? .1 : .02), c, 1); Word(shapes[j], x + size * .33, middle + size * .35, size, On(c), 1); Icon(r.Words[j].Text, x + tape - size * .08, middle - high * .46, size * .7, a - .12); Pop();
                    }
                    if (!back) x += tape + size * .12;
                }
            }
        }

        /// <summary>The word being sung fills the whole width. Each one pushes the last off the top.</summary>
        void Poster(Row r, int k)
        {
            void Big(Row row, int j, double shift)
            {
                var s = Shape.Of(row.Words[j].Text.Trim(), heavy); var b = s.Bounds; if (b.IsEmpty) return;
                double z = Math.Min(w * (tile ? 1.02 : .97) / b.Width, h * .94 / Math.Max(b.Height, 74)); var m = Matrix.Identity; m.Translate(-b.X - b.Width / 2, -b.Y - b.Height / 2); m.Scale(z, z); m.Translate(cx, cy + shift * h * 1.04);
                { Behind(s, m, z * 100, prefs.Words ? hi : fg, 1); Put(s.Outline, m, Finish(prefs.Words ? hi : fg, 1, z * 100)); }
            }
            double a = Age(r, k), u = Ease.Out(a / .3); dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
            if (u < 1 && Near(r, k, -1) is { } old && (old.Row == r || r.Time - old.Row.Time < 12)) Big(old.Row, old.Word, -Math.Max(0, u));
            if (a > 0) Big(r, k, 1 - u);
            dc.Pop();
        }

        /// <summary>The song as one long line that slides past the middle.</summary>
        void Strip(Row r, int k)
        {
            double size = Math.Min(fs * 2.1, h * .46), space = size * .3, slide = 0;
            for (int d = 0; d > -5; d--) if (Near(r, k, d) is { } x) slide += 1 - Ease.Spring(Age(x.Row, x.Word), 11, .86);
            var near = Enumerable.Range(-9, 19).Select(d => (D: d, At: Near(r, k, d))).Where(x => x.At != null).Select(x => { var s = Shape.Of(x.At!.Value.Row.Words[x.At.Value.Word].Text.Trim(), heavy); return (x.D, x.At.Value.Row, x.At.Value.Word, Shape: s, Wide: s.Width * size / 100); }).ToArray();
            var centres = new double[near.Length]; for (int n = 1; n < near.Length; n++) centres[n] = centres[n - 1] + (near[n - 1].Wide + near[n].Wide) / 2 + space * (near[n].Row == near[n - 1].Row ? 1 : 3);
            double pos = Math.Clamp(-slide - near[0].D, 0, near.Length - 1); int at = Math.Min((int)pos, Math.Max(0, near.Length - 2)); double camera = near.Length == 1 ? 0 : Ease.Lerp(centres[at], centres[at + 1], pos - at);
            double y = cy + size * .345; Box(0, cy - size * .78, w, Math.Max(2, size * .035), 0, muted, .35); Box(0, cy + size * .74, w, Math.Max(2, size * .035), 0, muted, .35);
            for (int n = 0; n < near.Length; n++)
            {
                double x = cx + centres[n] - camera - near[n].Wide / 2; if (x > w || x + near[n].Wide < 0) continue;
                double a = Age(near[n].Row, near[n].Word), lit = Ease.Clamp(a / .14); Color c = prefs.Words ? Ease.Mix(hi, fg, Ease.InOut((a - Length(near[n].Row, near[n].Word)) / .5)) : fg;
                Word(near[n].Shape, x, y, size, Ease.Mix(muted, c, lit), Ease.Lerp(.42, near[n].D < 0 ? .85 : 1, lit));
            }
        }

        void Stamp((Color Color, double Alpha) dot, Point p, double r)
        {
            var at = place.Transform(p); view.Dots!.Dot(at.X, at.Y, r * place.M11, dot.Color, dot.Alpha * fade);
        }

        /// <summary>A word holds while it is sung, then burns away into sparks and leaves its trace.</summary>
        void Burn(Row r, bool leaving)
        {
            var b = Flow(r.Words, Math.Min(fs * 1.3, h * .28), w * .9, 2); double lower = h * .07;
            foreach (var item in b.Items)
            {
                double a = Age(r, item.Word); if (a <= 0) break;
                double x = w * .05 + (w * .9 - b.Widths[item.Line]) * align + item.X, y = Baseline(b, item.Line, cy + lower), k2 = b.Size / 100, burn = leaving ? 9 : a - Length(r, item.Word) * .8, u = Ease.Spring(a, 17, .7), gone = Ease.InOut(burn / .5);
                Word(item.Shape, x, y + (1 - u) * b.Size * .35, b.Size, prefs.Words ? Ease.Mix(hi, fg, gone) : fg, Ease.Clamp(a / .1) * Ease.Lerp(1, .42, gone));
                if (burn <= 0 || burn > 1.7 || !animate) continue;
                var dots = item.Shape.Dots(); int skip = Math.Max(1, dots.Length / (tile ? 90 : 320));
                for (int n = 0; n < dots.Length; n += skip)
                {
                    double seed = Seed(n + 1.5), life = burn - seed * .5; if (life <= 0 || life > 1.2) continue; double v = life / 1.2, wind = Math.Sin(seed * 40 + life * 5) * b.Size * .16 * v + b.Size * .35 * v * v;
                    var p = new Point(x + dots[n].X * k2 + wind, y + dots[n].Y * k2 - b.Size * (1.1 + seed) * v * (.5 + .5 * v)); Stamp((Ease.Mix(Ease.Mix(hi, Colors.White, .45), hi, v * 2), Math.Pow(1 - v, 1.4)), p, b.Size * .03 * (1 - .6 * v) + .4);
                }
            }
        }
    }
}
