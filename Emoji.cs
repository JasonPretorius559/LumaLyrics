using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luma;

/// <summary>Colour emoji for words that have an obvious one. WPF only draws them in one colour, so the layers of Windows' own emoji font are put together here.</summary>
static class Emoji
{
    // Each group is an emoji followed by the words it stands for.
    static readonly Dictionary<string, int> words = Read("""
        ❤ love loved lover lovers loving heart hearts adore|💔 heartbreak heartbroken broken|💋 kiss kissed kisses kissing lips|🔥 fire fires flame flames burn burned burning hot lit|💧 water drop drops|💦 sweat splash|🌧 rain raining rainy|⛈ storm storms thunder|⚡ lightning electric energy power|🌈 rainbow rainbows|❄ snow snowing ice frozen cold winter freeze|☀ sun sunny sunshine summer sunlight daylight|🌅 morning sunrise dawn sunset horizon|🌙 moon moonlight midnight|🌃 night nights tonight|⭐ star stars|✨ light lights shine shining glow glowing sparkle magic shimmer|☁ cloud clouds cloudy|💨 wind winds breeze smoke blow|🌊 ocean sea wave waves tide|🏖 beach shore|🏝 island paradise|⛰ mountain mountains hill hills|🌲 forest woods|🌳 tree trees|🌹 rose roses|🌸 flower flowers bloom blossom spring|🍂 autumn leaves|🌍 world earth|🚀 rocket space fly flying flew|🪽 wing wings|👼 angel angels|😈 devil devils demon demons wicked|👻 ghost ghosts haunted|💀 dead die dying skull death bones|🧠 mind brain|👀 eyes eye look looking watch watching stare see|👂 ear ears listen hear|👄 mouth|✋ hand hands touch|🤝 together friend friends|👣 feet footsteps|😭 cry crying cried tears tear|😢 sad sorrow lonely|😂 laugh laughing laughter funny|😊 smile smiling smiles happy|😡 angry anger mad hate rage|😱 scream screaming scared fear afraid|😴 sleep sleeping asleep dream dreams dreaming dreamed tired|🥰 baby darling honey sweetheart|👸 queen princess|🤴 king prince|👑 crown|👶 child kid kids|👩 mama mother mom woman|👨 father daddy papa|👧 girl girls|👦 boy boys|💃 dance dancing dancer danced|🎧 music melody tune song songs|🎤 sing singing sang singer|🎸 guitar|🥁 drum drums beat beats|🎹 piano|📻 radio|🔔 bell bells|🎉 party celebrate celebration|🍾 champagne|🍷 wine|🍺 beer drunk|🥃 whiskey liquor|☕ coffee|🍒 cherry cherries|🍓 strawberry strawberries|🍑 peach peaches|🍋 lemon lemonade|🍎 apple|🍯 sugar sweet candy|💎 diamond diamonds jewel|💍 ring rings marry married wedding|💰 money cash rich|🏆 win winner winning champion|🎲 game games luck gamble|🃏 joker|🚗 car cars drive driving|🛣 road roads highway street streets|🚆 train trains|✈ plane planes airplane|⛵ boat boats sail sailing ship ships|🏠 home house|🚪 door doors|🪟 window windows|🛏 bed|🪞 mirror mirrors|🔑 key keys|⛓ chain chains|📱 phone call calling called|✉ letter letters|📖 book story stories|📷 picture pictures photo photograph|🎬 movie movies|⏰ time clock hour hours|🕯 candle candles|💣 bomb explode|🔫 gun guns bullet bullets|🗡 knife blade sword|🐦 bird birds|🦋 butterfly butterflies|🐺 wolf wolves|🦁 lion lions|🐍 snake snakes|🐴 horse horses|🐶 dog dogs|🐱 cat cats|🏃 run running ran|🧗 climb climbing|👋 goodbye bye hello wave|🙏 pray praying prayer prayers please|⛪ church|🌌 heaven sky skies universe|🩸 blood bleed bleeding|💊 drug drugs medicine pill|🥇 gold golden|💙 blue|💚 green|💜 purple violet|🖤 black|🏙 city town|🗽 york|🗼 paris|🌴 california|💯 hundred|🤫 secret secrets quiet silence whisper|🤔 think thinking wonder|🤪 crazy insane|😎 cool
        """);
    static Dictionary<string, int> Read(string list)
    {
        var found = new Dictionary<string, int>();
        foreach (var group in list.Split('|')) { var parts = group.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); foreach (var word in parts.Skip(1)) found.TryAdd(word, char.ConvertToUtf32(parts[0], 0)); }
        return found;
    }
    /// <summary>The emoji for a word as a code point, or 0.</summary>
    public static int For(string word)
    {
        var key = new StringBuilder(); foreach (char c in word) if (char.IsLetter(c)) key.Append(char.ToLowerInvariant(c)); else if (c is '\'' or '’' && key.Length > 0 && word.EndsWith("s", StringComparison.OrdinalIgnoreCase)) break;
        string x = key.ToString(); if (x.Length < 3) return 0;
        if (words.TryGetValue(x, out int code) || x.EndsWith('s') && words.TryGetValue(x[..^1], out code) || x.EndsWith("in") && words.TryGetValue(x + "g", out code)) return code; // "burnin'"
        return 0;
    }

    static readonly Dictionary<int, ImageSource?> drawn = new();
    static readonly System.Threading.Tasks.Task<Sheet?> sheet = System.Threading.Tasks.Task.Run(Sheet.Open);
    /// <summary>Starts reading the font, so the first emoji of a song is not missed.</summary>
    public static void Warm() => _ = sheet;
    /// <summary>The picture for a code point, or null while the font is being read or when it has none.</summary>
    public static ImageSource? Picture(int code)
    {
        if (drawn.TryGetValue(code, out var held)) return held;
        if (!sheet.IsCompleted) return null;
        return drawn[code] = sheet.Result?.Draw(code);
    }
    internal static IEnumerable<int> All => words.Values.Distinct();
    public static bool Test()
    {
        if (For("Love,") != 0x2764 || For("burnin'") != 0x1F525 || For("moon's") != 0x1F319 || For("the") != 0 || For("love") == For("rain")) return false;
        // Without the Windows emoji font there is nothing to draw, which is allowed.
        var s = sheet.Result; return s == null || words.Values.Distinct().Count(x => s.Draw(x) != null) > 100;
    }

    /// <summary>The colour tables of the font: each emoji is a stack of plain shapes, every one with its own colour.</summary>
    sealed class Sheet
    {
        GlyphTypeface face = null!; byte[] bases = [], layers = [], colours = [];
        static int U16(byte[] b, int at) => b[at] << 8 | b[at + 1];
        public static Sheet? Open()
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf"); if (!File.Exists(path)) return null;
                using var file = File.OpenRead(path);
                byte[] Take(long at, int count) { var b = new byte[count]; file.Position = at; file.ReadExactly(b); return b; }
                static uint U32(byte[] b, int at) => (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);
                var head = Take(0, 12); int tables = U16(head, 4); var list = Take(12, tables * 16); long colr = 0, cpal = 0;
                for (int i = 0; i < tables; i++) { string tag = Encoding.ASCII.GetString(list, i * 16, 4); if (tag == "COLR") colr = U32(list, i * 16 + 8); if (tag == "CPAL") cpal = U32(list, i * 16 + 8); }
                if (colr == 0 || cpal == 0) return null;
                var c = Take(colr, 14); var p = Take(cpal, 14); int count = U16(p, 2), first = U16(p, 12);
                return new() { face = new GlyphTypeface(new Uri(path)), bases = Take(colr + U32(c, 4), U16(c, 2) * 6), layers = Take(colr + U32(c, 8), U16(c, 12) * 4), colours = Take(cpal + U32(p, 8) + first * 4, count * 4) };
            }
            catch (Exception) { return null; }
        }
        public ImageSource? Draw(int code)
        {
            if (!face.CharacterToGlyphMap.TryGetValue(code, out ushort glyph)) return null;
            int low = 0, high = bases.Length / 6 - 1, at = -1;
            while (low <= high) { int mid = (low + high) / 2, g = U16(bases, mid * 6); if (g == glyph) { at = mid * 6; break; } if (g < glyph) low = mid + 1; else high = mid - 1; }
            if (at < 0) return null;
            // A white edge, like a sticker, keeps the dark ones visible on dark backgrounds.
            var parts = new DrawingGroup(); var edge = new DrawingGroup(); var white = new Pen(Brushes.White, 9) { LineJoin = PenLineJoin.Round }; white.Freeze();
            using (var under = edge.Open()) using (var dc = parts.Open())
                for (int i = U16(bases, at + 2), n = U16(bases, at + 4); n > 0; i++, n--)
                {
                    int ink = U16(layers, i * 4 + 2) * 4; if (ink + 4 > colours.Length) continue;
                    var b = new SolidColorBrush(Color.FromArgb(colours[ink + 3], colours[ink + 2], colours[ink + 1], colours[ink])); b.Freeze(); var shape = face.GetGlyphOutline((ushort)U16(layers, i * 4), 100, 100); dc.DrawGeometry(b, null, shape); if (b.Color.A > 200) under.DrawGeometry(Brushes.White, white, shape);
                }
            var box = edge.Bounds; if (box.IsEmpty) box = parts.Bounds; if (box.IsEmpty) return null;
            // Kept as one picture, because a dozen shapes a frame would cost far more.
            const int size = 256; double k = (size - 4) / Math.Max(box.Width, box.Height); var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) { dc.PushTransform(new MatrixTransform(k, 0, 0, k, size / 2.0 - (box.X + box.Width / 2) * k, size / 2.0 - (box.Y + box.Height / 2) * k)); dc.DrawDrawing(edge); dc.DrawDrawing(parts); }
            var picture = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32); picture.Render(v); picture.Freeze(); return picture;
        }
    }
}
