using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luma;

/// <summary>The ways lyrics can look: their names, sample colours and backdrops.</summary>
public partial class Player
{
    /// <summary>Card and inks colour the sample. Field is the base, glow and deep colour of the backdrop.</summary>
    sealed record Look(string Name, string Mood, string Caption, string Card, string Ink, string Lit, string Rest, string[] Field)
    {
        public string Face { get; init; } = "Inter"; public string Finish { get; init; } = ""; public string Pattern { get; init; } = ""; public bool Round { get; init; } = true;
    }
    /// <summary>As they come in the Classic theme.</summary>
    static readonly Look[] Plain = [
        new("Lines", "Calm", "Lyrics that glide as you listen", "#14505D", "#FFFFFF", "#FFFFFF", "#A9C6CB", ["14505D", "A8623A", "0B2F3A"]),
        new("Verse", "Calm", "Read a whole verse ahead", "#E9E4F5", "#2A2050", "#6A3FC8", "#7E76A0", ["3B3270", "8C5AA8", "1A1638"]),
        new("Sweep", "Calm", "Colour follows the voice", "#F3C64E", "#2B1D00", "#8A4B00", "#6B531A", ["7A4A12", "D9962F", "3A2208"]),
        new("Haze", "Calm", "Letters gather out of the mist", "#5E6B78", "#FFFFFF", "#FFFFFF", "#C9D1D8", ["4A5663", "9AA8B0", "242C35"]),
        new("Tide", "Calm", "Words rise on a waterline", "#DCEBF7", "#0B4C86", "#2F7FC4", "#5C87AB", ["1D5C94", "7FB4D8", "0C2F52"]),
        new("Thread", "Playful", "A conversation with the song", "#E3EDEF", "#1D1D1F", "#6A3FC8", "#77777D", ["4A3A86", "B5668C", "221B45"]),
        new("Skyline", "Playful", "Letters build a city", "#1C1F3B", "#FFD9A0", "#F4845F", "#A5A8C8", ["2A2F5C", "C4685A", "12142B"]),
        new("Departures", "Playful", "The song on a station board", "#26292E", "#F7E9C3", "#FFC94A", "#9BA0A8", ["30363D", "6E5B34", "15181C"]),
        new("Labels", "Playful", "Every word stuck down by hand", "#CFE6D4", "#17402A", "#1E8E4E", "#5B8069", ["1F5B3E", "9FB85A", "0E2E20"]),
        new("Code", "Playful", "The song, written as a program", "#0F131B", "#CDD6E2", "#FFFFFF", "#8E9EB0", ["1B2433", "3A5C8C", "0A0D14"]),
        new("Poster", "Bold", "One word, edge to edge", "#D8412F", "#FFF3E6", "#FFF3E6", "#F6B9A8", ["B23424", "E8804A", "571610"]),
        new("Marquee", "Bold", "The song as one long line", "#0F1E4A", "#FFFFFF", "#7FE3FF", "#93A0CC", ["18306E", "3E8FB0", "0A1433"]),
        new("Embers", "Bold", "Sung words burn away as sparks", "#1B1210", "#FFE7D1", "#FF8A3D", "#A98C7C", ["3A1C14", "B4531F", "140A08"]),
        new("Sigil", "Bold", "Chrome words with blades behind them", "#14161C", "#EEF2F7", "#DCE6F2", "#7E8490", ["1A1E28", "4A5A78", "090B10"]),
        new("Tag", "Bold", "Sprayed on, and running", "#2A2F36", "#FFFFFF", "#FFD23F", "#A0A6AE", ["2E343C", "8A5A2E", "14171B"]),
        new("Fisheye", "Bold", "The whole stage, warped", "#0E1A3C", "#FFFFFF", "#7FE3FF", "#93A0CC", ["12214C", "4A4FA8", "080E22"]),
        new("Warp", "Bold", "The line bends past the lens", "#3A1030", "#FFFFFF", "#FF9AD5", "#BE93B0", ["4A1540", "B8508A", "1E0818"]),
        new("Lens", "Retro", "Words swell behind a glass lens", "#0E6E78", "#FFFFFF", "#FFE27A", "#A5D3D6", ["0F5F6B", "4FB3A9", "082E38"]),
        new("Fishbowl", "Retro", "The line swims past the glass", "#F2D9CE", "#5B2333", "#C43D5B", "#A67F83", ["7A3346", "E39A7B", "351320"]),
        new("Slots", "Retro", "Three drums and a payout", "#7C1F2D", "#FFE9C9", "#FFC94A", "#D9A3A0", ["6E1C2A", "D08A3A", "2E0A12"]),
        new("Vinyl", "Retro", "Words lift off a record", "#D9D2C3", "#2A2622", "#C2502E", "#8B8377", ["4A4038", "B8763F", "1A1613"]),
        new("Rose", "Retro", "A flower made of dust", "#2B1224", "#FFD9E6", "#FF6F9C", "#A98296", ["4A1A38", "C4567F", "1C0916"]),
        new("Constellation", "Retro", "Every word lights a star", "#101A3C", "#FFFFFF", "#FFE08A", "#8C99C4", ["16234F", "5A5FA8", "080D22"]),
        new("Branches", "Retro", "The line grows and comes into leaf", "#E6EBD3", "#33401F", "#5E8C2A", "#8A9472", ["33502B", "A8B255", "16240F"]),
        new("Web", "Retro", "Spun one word at a time", "#23262B", "#FFFFFF", "#9FE0D2", "#8D949C", ["2B343B", "5F8F8B", "111518"]),
        new("Flash", "Retro", "One word at a time, full force", "#FFD02E", "#1A1400", "#1A1400", "#8A6C00", ["8A5A00", "FFC23A", "2E1C00"]),
        new("Moments", "Retro", "Short phrases with an emoji", "#D7E3FF", "#1B2B5E", "#3D5BD9", "#7D8BB8", ["2E3F86", "8FA8E8", "131B40"])
    ];
    static readonly string[] Styles = Plain.Select(x => x.Name).ToArray();
    static Look LookOf(string name) => Looks.FirstOrDefault(x => x.Name == name) ?? Looks[0];

    /// <summary>Carries settings from before version 2 over to the look that replaced each old one.</summary>
    static string Successor(string old) => old switch
    {
        "Classic" => "Lines",
        "Karaoke" => "Sweep",
        "Silk" => "Haze",
        "Messages" => "Thread",
        "Song Wall" => "Verse",
        "Wall" => "Skyline",
        "Butter" => "Moments",
        "Fisheye Visual" => "Fisheye",
        "Codestyle" or "Codestyle Visual" => "Code",
        "Slot Machine" => "Slots",
        "Flashbang" or "Flashbang Visual" => "Flash",
        "Fishbang" => "Fishbowl",
        "Record" => "Vinyl",
        "Magnetic Rose" => "Rose",
        _ => old
    };
    static void Migrate(Preferences p)
    {
        var fresh = new Preferences(); int from = p.Design; p.Design = 3; if (from >= 3) return;
        // Version 3 brought themes, with lettering of their own. A typeface that was picked by hand stays.
        if (p.Font is "Inter" or "Segoe UI") p.Font = fresh.Font; if (p.Backdrop == 1) p.Backdrop = fresh.Backdrop; p.Auto = false;
        if (from == 2) return;
        p.Style = Successor(p.Style); p.Pinned = (p.Pinned ?? []).Select(Successor).Where(Styles.Contains).ToHashSet();
        // Colours the person chose stay. The old defaults make way for the new ones.
        if (p.Text == "#FFF4DE") p.Text = fresh.Text;
        if (p.Accent == "#FFAC82") { p.Accent = fresh.Accent; }
        if (p.Secondary == "#C3B5D0") p.Secondary = fresh.Secondary;
    }

    // Two backdrops are enough for a crossfade. Repainting them keeps graphics memory level however many looks are tried.
    readonly (string Sky, WriteableBitmap? Bitmap, ImageBrush? Brush)[] skies = [("", null, null), ("", null, null)];
    int newestSky;
    int activeIndex => Math.Max(0, Array.IndexOf(Styles, prefs.Style));
    /// <summary>A still, softly lit field in the look's own colours.</summary>
    ImageBrush Sky(int n)
    {
        string key = string.Concat(Looks[n].Field); int held = Array.FindIndex(skies, x => x.Sky == key);
        if (held >= 0) { newestSky = held; return skies[held].Brush!; }
        const int w = 960, h = 600;
        var tones = Looks[n].Field.Select(x => Convert.ToInt32(x, 16)).ToArray(); var pixels = new int[w * h];
        System.Threading.Tasks.Parallel.For(0, h, y =>
        {
            uint seed = (uint)(y + 1) * 2654435769; seed = (seed ^ seed >> 15) * 2246822519; seed = (seed ^ seed >> 13) * 3266489917 | 1;
            double v = (double)y / h;
            for (int x = 0; x < w; x++)
            {
                double u = (double)x / w;
                double gx = (u - .88) / .5, gy = (v - .1) / .62, dx = (u - .42) / .75, dy = (v - 1.08) / .7, glow = Ease.InOut(1.15 - Math.Sqrt(gx * gx + gy * gy)), deep = Ease.InOut(1.1 - Math.Sqrt(dx * dx + dy * dy));
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; double dither = (seed >> 8) / 16777216.0 - .5; int all = 0;
                for (int shift = 16; shift >= 0; shift -= 8)
                {
                    double C(int i) => tones[i] >> shift & 255;
                    all |= (int)Math.Clamp(Ease.Lerp(Ease.Lerp(C(0), C(1), glow * .82), C(2), deep * .9) + dither * 2.4 + .5, 0, 255) << shift;
                }
                pixels[y * w + x] = all;
            }
        });
        newestSky = 1 - newestSky; ref var slot = ref skies[newestSky];
        if (slot.Bitmap == null) { slot.Bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); slot.Brush = new ImageBrush(slot.Bitmap) { Stretch = Stretch.Fill }; }
        slot.Bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0); slot.Sky = key;
        return slot.Brush!;
    }

    static bool TestLooks()
    {
        // Every theme needs lettering that really is inside the app, and words that can be read on its own scene.
        if (Themes.Select(x => x.Name).Distinct().Count() != Themes.Length || Themes.Any(x => x.Tones.Length != 3 || x.Face != "Inter" && !Shape.Painted(x.Face) || Math.Abs(Glow(Shade(x.Ink)) - Glow(Shade(x.Tones[0]))) < .3)) return false;
        if (Shape.Own.Any(x => x != "Inter" && Shape.Of("Keep", new Typeface(Shape.Named(x), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)).Width is var w && Math.Abs(w - Shape.Of("Keep", new Typeface(Shape.Sans, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)).Width) < .01)) return false;
        string[] before = ["Classic", "Karaoke", "Silk", "Messages", "Butter", "Fisheye", "Fisheye Visual", "Codestyle", "Codestyle Visual", "Flashbang", "Flashbang Visual", "Fishbang", "Slot Machine", "Song Wall", "Wall", "Branches", "Constellation", "Web", "Record", "Magnetic Rose"];
        if (before.Any(x => !Styles.Contains(Successor(x))) || Styles.Distinct().Count() != Plain.Length) return false;
        var old = new Preferences { Design = 0, Style = "Messages", Pinned = ["Classic", "Karaoke", "Constellation"], Text = "#FFF4DE", Accent = "#112233" }; Migrate(old);
        return old is { Style: "Thread", Accent: "#112233", Text: "#FFFFFF", Design: 3 } && old.Pinned.SetEquals(["Lines", "Sweep", "Constellation"]);
    }
}
