using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Luma;

/// <summary>The Code look: the song is written out as a source file, one statement for every line that is sung.</summary>
public partial class Player
{
    enum Kind { Plain, Key, Call, Text, Number, Name, Note }
    /// <summary>A piece of code. Word is the sung word it carries, or -1 for the syntax around the words.</summary>
    sealed record Token(string Text, Kind Tint, int Word = -1, bool Space = false);
    sealed class Statement
    {
        public required Token[] Tokens; public required int Indent; public bool Opens, Closes;
        // Filled in by the layout. Line counts what is on screen, Number is what the gutter says.
        public double[] X = []; public int[] On = []; public int Line, Lines, Number;
    }

    /// <summary>Turns words into the statement that holds them. Lyrics that make poor identifiers go into strings.</summary>
    static Statement Compose(Word[] words, int block, int place, bool last, int room, HashSet<string> named)
    {
        var said = words.Select(x => x.Text.Trim()).ToArray(); int count = said.Length;
        bool Gap(int j) => j > 0 && (char.IsWhiteSpace(words[j - 1].Text[^1]) || char.IsWhiteSpace(words[j].Text[0]));
        var bare = said.Select(x => Regex.Replace(x, "[^A-Za-z0-9]", "")).ToArray();
        bool simple = bare.All(x => x != "") && said.All(x => x.All(c => c < 0x80 || c is '’' or '‘' or '“' or '”' or '…' or '–' or '—')) && char.IsLetter(bare[0][0]);
        string text = string.Concat(words.Select(x => x.Text)).Trim(), quote = text.Contains('"') ? "`" : "\"", id = string.Concat(bare).ToLowerInvariant();
        int indent = place == 0 ? 0 : 2; room -= indent;
        static Token P(string s) => new(s, Kind.Plain); static Token K(string s) => new(s, Kind.Key); static Token F(string s) => new(s, Kind.Call); static Token N(string s) => new(s, Kind.Name);
        string Camel(int j, int first) => j == first ? bare[j].ToLowerInvariant() : Gap(j) ? char.ToUpperInvariant(bare[j][0]) + bare[j][1..].ToLowerInvariant() : bare[j].ToLowerInvariant();
        IEnumerable<Token> Joined(int from, int to, Kind tint) => Enumerable.Range(from, to - from).Select(j => new Token(Camel(j, from), tint, j));
        IEnumerable<Token> Quoted() => Enumerable.Range(0, count).Select(j => new Token(said[j], Kind.Text, j, Gap(j))).Prepend(new(quote, Kind.Text)).Append(new(quote, Kind.Text));
        Statement Made(IEnumerable<Token> tokens, bool opens = false) => new() { Tokens = tokens.ToArray(), Indent = indent, Opens = opens };
        bool Fits(Statement s) => s.Tokens.Sum(x => x.Text.Length + (x.Space ? 1 : 0)) <= room;

        if (place == 0)
        {
            // Blocks take turns at being a function, a condition and a loop.
            if (simple && !named.Contains(id))
            {
                var head = (block % 3) switch
                {
                    1 => Made([K("if "), P("("), .. Joined(0, count, Kind.Name), P(") {")], true),
                    2 => Made([K("while "), P("("), .. Joined(0, count, Kind.Name), P(") {")], true),
                    _ when count > 2 && Gap(count - 1) => Made([K("function "), .. Joined(0, count - 1, Kind.Call), P("("), new(bare[^1].ToLowerInvariant(), Kind.Name, count - 1), P(") {")], true),
                    _ => Made([K("function "), .. Joined(0, count, Kind.Call), P("() {")], true)
                };
                if (Fits(head)) { if (block % 3 == 0) named.Add(id); return head; }
            }
            if (block % 3 == 0) return Made([K("function "), F("verse" + (block + 1)), P("("), N("words"), P(" = "), .. Quoted(), P(") {")], true);
            return Made([K(block % 3 == 1 ? "if " : "while "), P("("), N("song"), P("."), F("says"), P("("), .. Quoted(), P(")) {")], true);
        }
        // A line that already named a function is sung again by calling it.
        if (simple && named.Contains(id)) { var call = Made([.. Joined(0, count, Kind.Call), P("();")]); if (Fits(call)) return call; }
        if (text[0] is '(' or '[') return Made(Enumerable.Range(0, count).Select(j => new Token(said[j], Kind.Note, j, Gap(j))).Prepend(new("// ", Kind.Note)));
        if (text.Contains('?')) return Made([K("const "), N(place switch { 1 => "answer", 2 => "reply", _ => "truth" }), P(" = "), F("ask"), P("("), .. Quoted(), P(");")]);
        if (last && block % 3 == 0) return Made([K("return "), .. Quoted(), P(";")]);
        var choice = ((block * 5 + place) % 6) switch
        {
            0 when simple && count is > 2 and < 8 => Made([.. Enumerable.Range(0, count - 1).SelectMany(j => new[] { P(j == 0 ? "" : "."), new Token(bare[j].ToLowerInvariant(), j == 0 ? Kind.Name : Kind.Call, j) }).Skip(1), P("("), new(bare[^1].ToLowerInvariant(), Kind.Name, count - 1), P(");")]),
            3 when count is > 1 and < 7 && Enumerable.Range(1, count - 1).All(Gap) => Made([F("play"), P("(["), .. Enumerable.Range(0, count).SelectMany(j => new Token[] { new(j == 0 ? quote : quote + ", " + quote, Kind.Text), new(said[j], Kind.Text, j) }), new(quote, Kind.Text), P("]);")]),
            2 => Made([K("const "), N("line"), P(" = "), .. Quoted(), P(";")]),
            4 => Made([N("console"), P("."), F("log"), P("("), .. Quoted(), P(");")]),
            5 => Made([K("let "), N("feeling"), P(" = "), .. Quoted(), P(";")]),
            _ => null
        };
        return choice != null && Fits(choice) ? choice : Made([F("sing"), P("("), .. Quoted(), P(");")]);
    }

    /// <summary>The whole song as code, laid out for one width in characters.</summary>
    sealed class Listing
    {
        public readonly Dictionary<int, Statement> At = new(); public Statement? Import;
    }
    static readonly ConditionalWeakTable<Cue[], Dictionary<(int, string), Listing>> listings = new();
    static Listing List(Cue[] rows, Func<int, Row?> get, int room, string title, string artist, Func<string, double> measure)
    {
        var known = listings.GetOrCreateValue(rows); if (known.TryGetValue((room, title + "\n" + artist), out var held)) return held;
        if (known.Count > 12) known.Clear();
        var made = known[(room, title + "\n" + artist)] = new Listing(); int line = 0, number = 1, block = -1, place = 0; bool broken = true; var named = new HashSet<string>();
        void Lay(Statement s)
        {
            // Only a sung word may start a new line, and the syntax behind it goes along. Words split into syllables stay whole.
            var t = s.Tokens; s.X = new double[t.Length]; s.On = new int[t.Length]; double x = s.Indent; int on = 0; var wide = t.Select(n => measure(n.Text)).ToArray();
            for (int n = 0; n < t.Length; n++)
            {
                double need = wide[n]; for (int m = n + 1; m < t.Length && !t[m].Space; m++) need += wide[m];
                if (t[n].Space) { if (x + 1 + need > room && x > s.Indent + 2) { on++; x = s.Indent + 2; } else x++; }
                s.X[n] = x; s.On[n] = on; x += wide[n];
            }
            s.Lines = on + 1;
            // Right-to-left words are read from the other end of the line they share.
            for (int y = 0; y <= on; y++)
            {
                var run = Enumerable.Range(0, t.Length).Where(n => s.On[n] == y && t[n].Word >= 0).ToArray(); if (run.Length < 2 || !run.Any(n => t[n].Text.Any(c => c is >= '\u0590' and < '\u0900' or >= '\uFB1D' and < '\uFEFF'))) continue;
                double from = s.X[run[0]], to = s.X[run[^1]] + wide[run[^1]]; foreach (int n in run) s.X[n] = from + to - s.X[n] - wide[n];
            }
        }
        string song = Identifier(title), by = Regex.Replace(artist.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (song != "" && by != "" && song.Length + by.Length + 18 <= room)
        {
            made.Import = new() { Indent = 0, Number = number++, Tokens = [new("import ", Kind.Key), new("{ ", Kind.Plain), new(song, Kind.Name), new(" } ", Kind.Plain), new("from ", Kind.Key), new("\"" + by + "\"", Kind.Text), new(";", Kind.Plain)] }; Lay(made.Import); line = 2; number++;
        }
        var sung = Enumerable.Range(0, rows.Length).Select(get).ToArray();
        for (int i = 0; i < rows.Length; i++)
        {
            if (sung[i] is not { } row) { broken = true; continue; }
            if (broken || place == 4) { block++; if (block > 0) { line += 2; number += 2; } place = 0; broken = false; }
            bool last = place == 3 || i + 1 >= rows.Length || sung[i + 1] == null; var s = Compose(row.Words, block, place, last && place > 0, room, named); Lay(s);
            s.Line = line; s.Number = number++; s.Closes = place == 0 && block > 0; line += s.Lines; place++; made.At[i] = s;
        }
        return made;
    }
    static string Identifier(string text)
    {
        // "Song (feat. Someone) - Remastered" is only "song" to a program.
        var parts = Regex.Matches(Regex.Replace(text, @"\s*[\(\[].*|\s+-\s.*|['’]", ""), "[A-Za-z0-9]+").Select(x => x.Value.ToLowerInvariant()).ToArray();
        if (parts.Length == 0 || !char.IsLetter(parts[0][0])) return "";
        return parts[0] + string.Concat(parts.Skip(1).Select(x => char.ToUpperInvariant(x[0]) + x[1..]));
    }

    static bool TestCode()
    {
        Row? Read(Cue[] all, int i) => string.IsNullOrWhiteSpace(all[i].Text) ? null : new(i, all[i].Time, all[i].Time + 4, Timings(all[i], all[i].Time + 4));
        var songs = new[] { Samples, Parse("[00:00]Hello \"you\" there\n[00:04](Ooh)\n[00:08]Is it love?\n[00:12]\n[00:16]שלום לכולם היום\n[00:20]夜に駆ける\n[00:24]24 7\n[00:28]A very long line that has to be carried over to the next one because it never seems to end at all") };
        foreach (var song in songs) foreach (int room in new[] { 20, 38, 60, 999 })
        {
            var made = List(song, i => Read(song, i), room, "", "", x => x.Length); int below = 0;
            for (int i = 0; i < song.Length; i++)
            {
                if (Read(song, i) is not { } row) continue; var s = made.At[i];
                // Every sung word appears exactly once, in order, and nothing overlaps the statement before it.
                if (!s.Tokens.Where(x => x.Word >= 0).Select(x => x.Word).SequenceEqual(Enumerable.Range(0, row.Words.Length)) || s.Line < below || s.Tokens.Count(x => x.Text.Contains('{')) != (s.Opens ? 1 : 0)) return false;
                below = s.Line + s.Lines;
            }
        }
        return Identifier("Don't Stop (feat. X) - Live") == "dontStop" && Identifier("夜") == "";
    }

    sealed partial class Score
    {
        static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");
        static readonly Dictionary<string, bool> even = new();
        /// <summary>A typeface of the person's own is kept when all of its letters are equally wide.</summary>
        FontFamily Even()
        {
            if (tile || prefs.Font is "Inter" or "Auto" || Shape.Painted(prefs.Font)) return Mono;
            if (!even.TryGetValue(prefs.Font, out bool fits)) { var f = new Typeface(prefs.Font); even[prefs.Font] = fits = Math.Abs(Shape.Of("i", f).Width - Shape.Of("M", f).Width) < .5; }
            return fits ? new FontFamily(prefs.Font + ", Cascadia Mono, Consolas") : Mono;
        }
        static readonly Color Paper = Color.FromRgb(15, 19, 27), Faint = Color.FromRgb(108, 122, 142);
        static Color Shade(Kind t) => t switch
        {
            Kind.Key => Color.FromRgb(255, 128, 176), Kind.Call => Color.FromRgb(122, 196, 255), Kind.Text => Color.FromRgb(174, 232, 150),
            Kind.Number => Color.FromRgb(255, 190, 110), Kind.Name => Color.FromRgb(255, 216, 138), Kind.Note => Color.FromRgb(142, 158, 176), _ => Color.FromRgb(205, 214, 226)
        };

        /// <summary>The first token of a line goes in a moment before it is sung, as far as the line before allows.</summary>
        double Birth(Row r)
        {
            double at = r.Time - .32; if (Neighbour(r, -1) is { } old) at = Math.Max(at, old.Words[^1].Start + .14); return Math.Min(at, r.Time - .02);
        }

        /// <summary>Nothing is sung here: before the first line, or while the band plays.</summary>
        void Break(int i)
        {
            Row? before = null; for (int n = i; n >= 0 && before == null; n--) before = Get(n);
            int from = i, to = i + 1; while (from > 0 && Get(from - 1) == null) from--; while (to < rows.Length && Get(to) == null) to++;
            Code(before, from < 0 ? 0 : rows[from].Time, to < rows.Length ? rows[to].Time : 0);
        }

        /// <summary>A source file that is typed as the song is sung. Until is when the singing starts again during a break.</summary>
        void Code(Row? r, double from = 0, double until = 0)
        {
            var type = new Typeface(Even(), FontStyles.Normal, prefs.Bold && !tile ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal); double em = Shape.Of("0", type).Width / 100, size, cw, lh; string plain = tile || compact ? "" : host.title, by = plain == "" ? "" : host.artist;
            double Wide(string s) => s.All(c => c < 0x80) ? s.Length : Shape.Of(s.TrimEnd(' ') is { Length: > 0 } x ? x : "0", type).Width / 100 / em + (s.Trim() == "" ? s.Length - 1 : s.Length - s.TrimEnd(' ').Length);
            Listing Listed(int room) => List(rows, Get, room, plain, by, Wide);
            // Typing the next line begins just before it is sung.
            var next = r != null ? Neighbour(r, 1) : Enumerable.Range(0, rows.Length).Select(Get).FirstOrDefault(x => x != null);
            if (next != null && now >= Birth(next)) { r = next; until = 0; }

            if (compact)
            {
                if (r == null) return; var one = Listed(999).At[r.Index]; double all = one.Tokens.Select((x, n) => one.X[n] + Wide(x.Text)).Max() - one.Indent; size = Math.Min(h * .46, w * .94 / all / em); cw = size * em;
                Type(r, one, w * .03 + (w * .94 - all * cw) * align - one.Indent * cw, cy + size * .34, 0, true, 1); return;
            }

            // A file is easiest to read at about forty letters a line, whatever the screen.
            size = tile ? Math.Min(12.5, w / 22) : Math.Min(fs * .42, h * .1); int gutter = tile ? 3 : 4; double edge = tile ? 0 : size * .5, room = view.Wall && !view.Sample ? w * .9 : w; if (!tile) size = Math.Min(size, (room - edge * 2) / (26 + gutter) / em);
            cw = size * em; lh = size * 1.6; int cols = Math.Clamp((int)((room - edge * 2) / cw) - gutter, 18, 90); double wide = room, left = (w - wide) / 2, text = left + edge + gutter * cw;
            var file = Listed(cols); bool bars = !tile && h > size * 9; double bar = size * 1.5, top = tile ? h * .06 : bars ? bar + size * .35 : size * .35, low = tile ? h : bars ? h - bar * .9 : h - size * .2;
            var body = new Rect(left, 0, wide, h);
            if (!tile) dc.DrawRoundedRectangle(Ink(Paper, view.Overlay ? .84 : .9), null, body, size * .5, size * .5);

            // Where the file is scrolled to, in lines. It fills from the top before it starts to move.
            int Bottom(Row? x) => x != null ? file.At[x.Index].Line + file.At[x.Index].Lines : file.Import != null ? 1 : 0;
            double anchor = top + Math.Floor((low - top) / lh * .72) * lh, full = (anchor - top) / lh, scroll = Math.Max(full, Bottom(r));
            for (var (x, n) = (r, 0); x != null && n < 4; n++) { var old = Neighbour(x, -1); scroll -= (Math.Max(full, Bottom(x)) - Math.Max(full, Bottom(old))) * Ease.Settle(Age(Birth(x)), 11); x = old; }
            double Y(double line) => anchor + (line - scroll) * lh;
            void Count(int number, double line) { string s = number.ToString(); Print(s, text - (s.Length + 1.2) * cw, Y(line) + size * 1.13, size, Faint, .75); }

            dc.PushClip(new RectangleGeometry(new Rect(left, Math.Max(0, top - size * .2), wide, Math.Max(1, low - top + size * .2))));
            double born = r == null ? 99 : Age(Birth(r)), rest = until > now && until - from >= 4 ? Ease.InOut((now - from) / .3) : 0; int end = Bottom(r);
            if (file.Import is { } head && Y(1) > 0) { Count(head.Number, 0); double all = head.Tokens.Sum(x => x.Text.Length), shown = r == null && animate ? all * Ease.Clamp((now - .3) / 1.4) : all; Plain(head, text, Y(0) + size * 1.13, .62, shown); }
            for (var x = r; x != null; x = Neighbour(x, -1))
            {
                var s = file.At[x.Index]; if (Y(s.Line + s.Lines) < top) break; bool current = x == r; double fresh = current ? Ease.InOut(born / .16) : 1;
                if (current && rest <= 0) Box(left, Y(s.Line + LastLine(x, s)) + lh * .02, wide, lh * .96, 0, Colors.White, .06 * fresh);
                Push(Matrix.Identity, fresh); Count(s.Number, s.Line); Pop();
                Type(x, s, text, Y(s.Line) + size * 1.13, lh, current && rest <= 0, current ? 1 : .64);
                if (!s.Closes) continue;
                // The brace of the block before was already on screen, and stays where it was.
                Count(s.Number - 2, s.Line - 2); Print("}", text, Y(s.Line - 2) + size * 1.13, size, Shade(Kind.Plain), .64);
            }
            if (r != null)
            {
                var s = file.At[r.Index]; double under = end + rest - (s.Opens ? 0 : s.Lines * Ease.Settle(born, 14)); Count(s.Number + (rest > .5 ? 2 : 1), under); Print("}", text, Y(under) + size * 1.13, size, Shade(Kind.Plain), (s.Opens ? Ease.InOut(born / .2) : 1) * .8);
            }
            if (rest > 0)
            {
                // A break in the singing is the program sleeping.
                caretCol = 9; double at = r == null ? file.Import != null ? 2 : 0 : end, y = Y(at) + size * 1.13, x = text + (r == null ? 0 : 2) * cw; string left2 = Math.Max(1, Math.Ceiling(until - now)).ToString();
                Box(left, Y(at) + lh * .02, wide, lh * .96, 0, Colors.White, .06 * rest); Push(Matrix.Identity, rest); if (r != null) Count(file.At[r.Index].Number + 1, at); else if (file.Import != null) Count(3, at);
                Print("sleep", x, y, size, Shade(Kind.Call), 1); Print("(", x + 5 * cw, y, size, Shade(Kind.Plain), 1); Print(left2, x + 6 * cw, y, size, Shade(Kind.Number), 1); Print(");", x + (6 + left2.Length) * cw, y, size, Shade(Kind.Plain), 1);
                Caret(x + (6 + left2.Length) * cw, y, now - from); Pop();
            }
            dc.Pop();

            if (!bars) return;
            // The tab says which song this is, and the strip below says where the caret stands.
            double small = size * .62, sw = small * em, line = bar * .5 + small * .34; string name = (Identifier(plain) is { Length: > 0 } known ? known : "song") + ".ts"; if (name.Length > 24) name = name[..20] + "….ts";
            Box(left, bar, wide, Math.Max(1, size * .03), 0, Colors.White, .1); Box(left + size * .35, bar - size * .09, (name.Length + 3.4) * sw + size * .5, size * .09, 0, hi, .9);
            Print("ts", left + size * .6, line, small, Shade(Kind.Call), .95); Print(name, left + size * .6 + sw * 3, line, small, Colors.White, .86);
            double foot = low + (h - low) * .5 + small * .34; Box(left, low, wide, Math.Max(1, size * .03), 0, Colors.White, .1); int row = r == null ? 1 : file.At[r.Index].Number + (rest > .5 ? 1 : 0);
            string place2 = "Ln " + row + (r == null ? "" : ", Col " + ((int)caretCol + 1)); Print(place2, left + size * .6, foot, small, Faint, 1); Print("TypeScript", left + wide - size * .6 - sw * 10, foot, small, Faint, 1);

            // ---- drawing on the grid ------------------------------------------------------------------------
            void Print(string s, double x, double y, double z, Color c, double alpha)
            {
                // Letter by letter, so counters do not fill the cache with every number they pass.
                foreach (char g in s) { if (g != ' ') Word(Shape.Of(g.ToString(), type), x, y, z, c, alpha); x += z * em; }
            }
            void Plain(Statement s, double x, double y, double alpha, double letters)
            {
                for (int n = 0; n < s.Tokens.Length && letters > 0; n++) { var k = s.Tokens[n]; Print(k.Text[..Math.Min(k.Text.Length, (int)Math.Ceiling(letters))], x + s.X[n] * cw, y, size, Shade(k.Tint), alpha); letters -= k.Text.Length; }
            }
            void Whole(string s, double x, double y, Color c, double alpha)
            {
                string bare = s.Trim(' '); if (bare != "") Word(Shape.Of(bare, type), x + (s.Length - s.TrimStart(' ').Length) * cw, y, size, c, alpha);
            }
            void Type(Row x, Statement s, double at, double y, double line, bool active, double alpha)
            {
                var t = s.Tokens; int first = Array.FindIndex(t, k => k.Word >= 0), last = Array.FindLastIndex(t, k => k.Word >= 0), on = 0; double caret = s.Indent, birth = Birth(x), told = 0;
                // The syntax in front is finished by the time the first word is sung.
                double front = t.Take(first).Sum(k => k.Text.Length), letters = front * Ease.Clamp(Age(birth) / Math.Max(.02, x.Words[0].Start - birth));
                for (int n = 0; n < first; n++)
                {
                    int take = Math.Min(t[n].Text.Length, (int)Math.Ceiling(letters)); if (take <= 0) break;
                    if (take == t[n].Text.Length) Whole(t[n].Text, at + s.X[n] * cw, y, Shade(t[n].Tint), alpha); else Print(t[n].Text[..take], at + s.X[n] * cw, y, size, Shade(t[n].Tint), alpha);
                    letters -= take; told += take; caret = s.X[n] + take;
                }
                if (told >= front)
                {
                    bool whole = true;
                    for (int n = first; n <= last; n++)
                    {
                        int word = t[n].Word >= 0 ? t[n].Word : t[n + 1].Word; if (word < 0) word = t.Skip(n).First(k => k.Word >= 0).Word;
                        double a = Age(x, word); if (a <= 0) { whole = false; break; }
                        double px = at + s.X[n] * cw, py = y + s.On[n] * line; on = s.On[n];
                        if (t[n].Word < 0) { Whole(t[n].Text, px, py, Shade(t[n].Tint), alpha); caret = s.X[n] + t[n].Text.Length; continue; }
                        // Letters go in at an even pace, quicker for quick words.
                        var shape = Shape.Of(t[n].Text, type); double d = Length(x, word), typed = Math.Min(d * .85, t[n].Text.Length * .05); int count = (int)Math.Ceiling(t[n].Text.Length * Ease.Clamp(a / Math.Max(.01, typed)));
                        Color ink = prefs.Words ? Ease.Mix(hi, Shade(t[n].Tint), Ease.InOut((a - d) / .5)) : Shade(t[n].Tint);
                        if (count >= t[n].Text.Length || shape.Letters.Length != t[n].Text.Length) { Word(shape, px, py, size, ink, alpha); caret = s.X[n] + shape.Width / 100 / em; }
                        else { Print(t[n].Text[..count], px, py, size, ink, alpha); caret = s.X[n] + count; }
                    }
                    // Like in an editor, the closing brackets are there from the start and are pushed along.
                    if (last + 1 < t.Length) { double push = whole ? Math.Min(0, caret - s.X[last + 1]) : caret - s.X[last + 1]; for (int n = last + 1; n < t.Length; n++) Whole(t[n].Text, at + (s.X[n] + push) * cw, y + on * line, Shade(t[n].Tint), alpha); }
                }
                if (!active) return;
                caretCol = caret; Caret(at + caret * cw, y + on * line, now - (x.Words[^1].Start + .3));
            }
            void Caret(double x, double y, double since)
            {
                if (tile && !view.Live) since = 0; if (since < .5 || !animate || (since - .5) % 1.06 > .5) Box(x, y - size * .86, Math.Max(1.5, size * .09), size * 1.12, 0, tile ? Colors.White : hi, 1);
            }
        }

        double caretCol;
        int LastLine(Row r, Statement s)
        {
            int on = 0; for (int n = 0; n < s.Tokens.Length; n++) if (s.Tokens[n].Word >= 0 && Age(r, s.Tokens[n].Word) > 0) on = s.On[n]; return on;
        }
    }
}
