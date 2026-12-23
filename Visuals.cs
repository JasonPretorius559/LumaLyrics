using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;

namespace Luma;

public class LyricView : FrameworkElement
{
    internal Player? Host;
    internal bool Sample, Overlay;
    internal string? Tile;
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (ActualWidth > 10 && ActualHeight > 10) Host?.Paint(this, dc);
    }
}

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
    static string Symbol(string word) => Symbols.GetValueOrDefault(NormalizeName(word), "✦");
    static Word[] Timings(Cue c, double end)
    {
        if (c.Words is { Length: > 0 }) return c.Words;
        var parts = Regex.Matches(c.Text, @"\S+\s*").Select(x => x.Value).ToArray();
        double total = parts.Sum(x => Math.Sqrt(x.Length)), sum = 0;
        return parts.Select(x => { double start = c.Time + (end - c.Time) * sum / total; sum += Math.Sqrt(x.Length); return new Word(start, x); }).ToArray();
    }
    Cue? cachedCue;
    Word[] timed = [];
    double cachedEnd;
    internal void Paint(LyricView view, DrawingContext dc)
    {
        double w = view.ActualWidth, h = view.ActualHeight;
        bool tile = view.Tile != null;
        bool demo = tile || view.Sample && cues.Length == 0;
        var rows = demo ? Samples : cues;
        if (rows.Length == 0) return;
        double now = tile ? 9.4 : demo ? (motion.Elapsed.TotalSeconds + 20 + shift) % 16 : clock.IsRunning ? clock.Elapsed.TotalSeconds % duration + shift : seconds + shift + (playing ? Math.Min(.65, sincePoll.Elapsed.TotalSeconds) : 0);
        int i = Array.FindLastIndex(rows, c => c.Time <= now);
        if (i < 0 || string.IsNullOrWhiteSpace(rows[i].Text)) return;
        var cue = rows[i];
        double end = i + 1 < rows.Length ? rows[i + 1].Time : demo ? 16 : duration > cue.Time ? duration : cue.Time + 4;
        if (cachedCue != cue || cachedEnd != end) { cachedCue = cue; cachedEnd = end; timed = Timings(cue, end); }
        if (timed.Length == 0) return;
        int k = Math.Max(0, Array.FindLastIndex(timed, x => x.Start <= now));
        double phase = Math.Clamp((now - timed[k].Start) / Math.Max(.05, (k + 1 < timed.Length ? timed[k + 1].Start : end) - timed[k].Start), 0, 1);
        string word = timed[k].Text.Trim(), style = view.Tile ?? prefs.Style;
        bool compact = !tile && h < 110, animate = prefs.Motion && SystemParameters.ClientAreaAnimation;
        double t = animate ? motion.Elapsed.TotalSeconds : 0;
        double fs = tile ? Math.Min(23, w * .083) : Math.Min(prefs.Size * (view.Sample ? Math.Clamp(w / 605, 1.1, 2.25) : 1), h * (compact ? .57 : .30));
        double cx = w / 2, cy = h / 2;
        double align = prefs.Align / 2.0;
        var (fg, hi, muted) = Inks();
        var family = new FontFamily(style.StartsWith("Code") ? "Consolas" : prefs.Font + ", Segoe UI");
        var face = new Typeface(family, prefs.Italic ? FontStyles.Italic : FontStyles.Normal, prefs.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        double density = VisualTreeHelper.GetDpi(view).PixelsPerDip;
        FormattedText Make(string text, double size, Brush ink, double max, Typeface? type = null)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, type ?? face, Math.Max(5, size), ink, density);
            if (ft.Width > max) ft.SetFontSize(Math.Max(7, size * max / ft.Width));
            ft.MaxTextWidth = Math.Max(2, max + 1); ft.MaxLineCount = 1; ft.Trimming = TextTrimming.CharacterEllipsis;
            return ft;
        }
        void Write(string text, double y, double size, Brush ink, double a = .5, double left = 0, double width = 0, bool highlight = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (width == 0) width = w - left * 2;
            var ft = Make(text, size, ink, width);
            if (highlight && prefs.Words)
            {
                int start = timed.Take(k).Sum(x => x.Text.Length);
                int length = Math.Min(text.Length - start, timed[k].Text.TrimEnd().Length);
                if (length > 0) ft.SetForegroundBrush(hi, start, length);
            }
            dc.DrawText(ft, new Point(left + (width - ft.Width) * a, y - ft.Height / 2));
        }
        string Row(int d) => i + d >= 0 && i + d < rows.Length ? rows[i + d].Text : "";
        void Icon(double x, double y, double size)
        {
            var label = Make(Symbol(word), size, hi, size * 1.4, new Typeface("Segoe UI Symbol"));
            dc.DrawText(label, new Point(x - label.Width / 2, y - label.Height / 2));
        }
        if (prefs.Shadow || view.Overlay)
        {
            dc.PushOpacity(.36); dc.DrawRoundedRectangle(Brushes.Black, null, new Rect(0, 0, w, h), 18, 18); dc.Pop();
        }
        double rise = animate ? Math.Max(0, 1 - (now - cue.Time) * 4) * fs * .33 : 0;
        if (compact)
        {
            Write(cue.Text, cy, fs, fg, align, 5, 0, true); return;
        }
        if (style is "Fisheye" or "Fisheye Visual")
        {
            double tilt = animate ? Math.Sin(t * 1.2) * 2.4 : 0;
            var upper = k > 0 ? timed[k - 1].Text.Trim() : Row(-1).Split(" ").Last();
            var lower = k + 1 < timed.Length ? timed[k + 1].Text.Trim() : Row(1).Split(" ").First();
            Write(upper, h * .17, fs * .65, muted);
            Write(lower, h * .84, fs * .65, muted);
            var big = Make(word, Math.Min(h * .47, fs * 1.85), Brushes.Black, w * .76, new Typeface(new FontFamily("Bodoni MT, Georgia"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal));
            dc.PushTransform(new RotateTransform(tilt, cx, cy));
            dc.DrawRoundedRectangle(fg, null, new Rect(cx - big.Width / 2 - 10, cy - big.Height * .39, big.Width + 20, big.Height * .81), 4, 4);
            dc.DrawText(big, new Point(cx - big.Width / 2, cy - big.Height * .51)); dc.Pop();
            if (style.EndsWith("Visual")) Icon(cx + big.Width / 2 + 40, cy, fs * .75);
        }
        else if (style is "Messages")
        {
            for (int d = -1; d <= 1; d++)
            {
                if (Row(d) == "") continue;
                var ft = Make(Row(d), d == 0 ? fs * .76 : fs * .48, d == 0 ? Brushes.Black : fg, w * .78);
                double x = (i + d) % 2 == 0 ? 6 : w - ft.Width - 36, y = cy + d * h * .31 + rise;
                double height = Math.Min(h * .30, ft.Height + 13);
                dc.DrawRoundedRectangle(d == 0 ? hi : Brush("#553F394F"), null, new Rect(x, y - height / 2, ft.Width + 29, height), height * .43, height * .43);
                dc.DrawText(ft, new Point(x + 14, y - ft.Height / 2));
            }
        }
        else if (style.StartsWith("Code"))
        {
            double ratio = (k + phase) / timed.Length;
            int n = (int)Math.Clamp(Math.Ceiling(cue.Text.Length * ratio), 1, cue.Text.Length);
            if (n < cue.Text.Length && char.IsHighSurrogate(cue.Text[n - 1])) n++;
            Write("// " + Row(-1), h * .22, fs * .47, muted, 0, 12);
            Write("> " + cue.Text[..n] + ((int)(t * 2) % 2 == 0 ? "▌" : ""), cy, fs * .81, hi, 0, 12, w - 80);
            Write(Row(1), h * .79, fs * .5, fg, 0, 12);
            if (style.EndsWith("Visual")) Icon(w - 36, cy, fs);
        }
        else if (style.StartsWith("Flash") || style == "Fishbang")
        {
            double pop = animate ? Math.Exp(-8 * phase) * .24 : 0;
            if (style != "Flashbang") Icon(cx, h * .16, fs * .72);
            Write(word.ToUpperInvariant(), cy, Math.Min(h * .49, fs * (1.8 + pop)), hi, .5, style == "Fishbang" ? w * .2 : 0);
            if (style == "Fishbang")
            {
                if (k > 0) Write(timed[k - 1].Text, cy, fs * .52, muted, 0, 0, w * .18);
                if (k + 1 < timed.Length) Write(timed[k + 1].Text, cy, fs * .52, muted, 1, w * .82, w * .18);
            }
            Write(cue.Text, h * .86, fs * .48, fg);
        }
        else if (style == "Slot Machine")
        {
            Icon(w * .10, cy, fs * 1.25);
            for (int j = 0; j < 3; j++)
            {
                int n = k / 3 * 3 + j; if (n >= timed.Length) break;
                double x = w * (.2 + j * .265);
                dc.DrawRoundedRectangle(Brush("#22FFFFFF"), null, new Rect(x, h * .23, w * .25, h * .54), 13, 13);
                Write(timed[n].Text.Trim(), cy + (animate && k == n ? fs * .65 * Math.Exp(-phase * 8) : 0), fs, n == k ? hi : fg, .5, x + 6, w * .25 - 12);
            }
        }
        else if (style == "Song Wall" || style == "Wall")
        {
            for (int d = -2; d <= 2; d++)
            {
                double dx = style == "Wall" ? Math.Sin(t * .6 + d) * w * .07 : 0;
                Write(Row(d), cy + d * h * .196 + rise, d == 0 ? Math.Min(fs, h * .20) : fs * (.54 - .08 * Math.Abs(d)), d == 0 ? fg : muted, align, w * .08 + dx, w * .84, d == 0);
            }
        }
        else if (style is "Record" or "Magnetic Rose")
        {
            var cursor = Mouse.GetPosition(view);
            if (view.Overlay) { var pt = System.Windows.Forms.Cursor.Position; cursor = view.PointFromScreen(new Point(pt.X, pt.Y)); }
            double r = Math.Min(h * .42, w * .19), x0 = w * .21;
            for (int j = 0; j < 420; j++)
            {
                double angle = j * 2.39996 + t * .54;
                double radius = r * Math.Sqrt(j / 420.0);
                if (style == "Magnetic Rose") radius *= .2 + .8 * Math.Abs(Math.Cos(2.5 * angle - t * .4));
                var p = new Point(x0 + radius * Math.Cos(angle), cy + radius * Math.Sin(angle));
                var v = p - cursor; double dist = v.Length;
                if (dist > 0 && dist < 48) p += v * ((48 - dist) / dist * .78);
                double dot = 1.25 + .55 * Math.Sin(j + t * 3);
                dc.DrawEllipse(j % 3 == 0 ? fg : hi, null, p, dot, dot);
            }
            Write(word, cy - fs * .35, fs * 1.24, hi, .5, w * .43, w * .54);
            Write(cue.Text, cy + fs * .72, fs * .48, fg, .5, w * .43, w * .54);
        }
        else if (style is "Constellation" or "Branches" or "Web")
        {
            int count = Math.Clamp(timed.Length, 1, 48);
            Point prev = new(0, 0);
            for (int j = 0; j < count; j++)
            {
                double u = (j + .5) / count;
                Point pt = style == "Web" ? new Point(cx + w * .4 * Math.Cos(u * 6.283), cy + h * .42 * Math.Sin(u * 6.283)) :
                    new Point(w * u, h * (.31 + .16 * Math.Sin(j * 2.4 + t * .56)));
                var pen = new Pen(j <= k ? hi : muted, 1.4);
                if (j > 0) dc.DrawLine(pen, prev, pt);
                if (style == "Web") dc.DrawLine(pen, new Point(cx, cy), pt);
                if (style == "Branches") dc.DrawLine(pen, pt, new Point(pt.X + 12, pt.Y - 18));
                double dot = j == k ? 6 : 3; dc.DrawEllipse(j <= k ? hi : muted, null, pt, dot, dot);
                prev = pt;
            }
            if (style == "Web")
            {
                dc.DrawRoundedRectangle(Brush("#FC201B2B"), null, new Rect(w * .07, h * .32, w * .86, h * .36), 16, 16);
                Write(cue.Text, cy, fs, fg, .5, w * .09, 0, true);
            }
            else Write(cue.Text, h * .74, fs, fg, .5, 6, 0, true);
        }
        else if (style == "Butter")
        {
            Icon(cx, h * .16, fs * .84);
            Write(cue.Text, cy + rise, fs, fg, .5, 6, 0, true);
            Write(Row(1), h * .82, fs * .56, muted);
        }
        else
        {
            if (style == "Karaoke")
            {
                Write(cue.Text, cy, fs * 1.23, fg, align, 6, 0, true);
                dc.DrawRoundedRectangle(hi, null, new Rect(6, h * .8, (w - 12) * (k + phase) / timed.Length, 3), 2, 2);
            }
            else
            {
                int inset = style == "Silk" ? 18 : 2;
                if (prefs.Context) Write(Row(-1), h * .19 + rise, fs * .52, muted, align, inset);
                Write(cue.Text, cy + rise, fs, fg, align, inset, 0, true);
                if (prefs.Context) Write(Row(1), h * .81 + rise, fs * .54, muted, align, inset);
                if (style == "Silk") dc.DrawRoundedRectangle(hi, null, new Rect(1, cy - fs * .6, 4, fs * 1.2), 2, 2);
            }
        }
    }
}
