using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Luma;

public partial class Player
{
    CancellationTokenSource? pending;
    string detail = "";
    record Track(string Title, string Artist, double Duration);
    static string NormalizeName(string text) => Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{N}]", "");
    static bool Matches(Track track, string name, string artist, double length) =>
        (NormalizeName(name) == NormalizeName(track.Title) || NormalizeName(BareTitle(name)) is { Length: > 0 } bare && bare == NormalizeName(BareTitle(track.Title))) &&
        (track.Artist == "" || NormalizeName(artist) == NormalizeName(track.Artist) || Artists(track.Artist).Select(NormalizeName).Intersect(Artists(artist).Select(NormalizeName)).Any(x => x != "")) &&
        (track.Duration <= 0 || Math.Abs(track.Duration - length) <= 5);
    /// <summary>A title without its guests and without what only describes the recording. "Remix", "Live" and the like stay: those are other songs.</summary>
    static string BareTitle(string title)
    {
        const string extra = @"(?:feat\.?|ft\.?|featuring|with|prod\.?)\s[^()\[\]]*|(?:official\s*)?(?:hd\s*|4k\s*)?(?:music\s*|lyrics?\s*)?(?:video|audio|visuali[sz]er|lyrics?)(?:\s*(?:hd|4k))?|official|hd|hq|4k|explicit|(?:\d{4}\s*)?(?:digital\s*)?remaster(?:ed)?(?:\s*\d{4})?(?:\s*version)?";
        string bare = Regex.Replace(title, @"\s*[(\[]\s*(?:" + extra + @")\s*[)\]]", "", RegexOptions.IgnoreCase);
        bare = Regex.Replace(bare, @"\s+(?:feat\.|ft\.|featuring)\s.*$|\s+-\s+(?:\d{4}\s*)?(?:digital\s*)?remaster(?:ed)?(?:\s*\d{4})?(?:\s*version)?\s*$", "", RegexOptions.IgnoreCase).Trim();
        return bare == "" ? title : bare;
    }
    static string[] Artists(string names) => Regex.Split(names, @"\s*[,;&•×]\s*|\s+(?:feat\.?|ft\.?|featuring|x|and)\s+", RegexOptions.IgnoreCase).Where(x => x.Trim() != "").ToArray();
    /// <summary>What to ask the lyric sites for, best first. A music video may carry the artist in its title and be signed by a channel.</summary>
    static Track[] Asked(Track track, bool browser)
    {
        string by = browser ? Regex.Replace(track.Artist, @"\s+-\s+Topic$|\s*VEVO$", "", RegexOptions.IgnoreCase) : track.Artist; var asked = new System.Collections.Generic.List<Track> { track with { Title = BareTitle(track.Title), Artist = by } };
        if (Artists(by) is { Length: > 1 } several) asked.Add(asked[0] with { Artist = several[0] });
        if (browser && Regex.Match(asked[0].Title, @"^(.+?)\s+[-–—]\s+(.+)$") is { Success: true } parts) asked.Add(track with { Title = BareTitle(parts.Groups[2].Value.Trim('"', '“', '”', ' ')), Artist = parts.Groups[1].Value });
        return asked.Distinct().ToArray();
    }

    // ---- players -------------------------------------------------------------------------------------------------
    string album = "", youTubeMusicIn = ""; DateTime soughtYouTubeMusic;
    static bool Has(string id, params string[] names) => names.Any(x => id.Contains(x, StringComparison.OrdinalIgnoreCase));
    static bool IsSpotify(string id) => Has(id, "Spotify");
    /// <summary>The site opened or installed as an app, whose name Windows cuts short, or one of the desktop apps made around it.</summary>
    static bool IsYouTubeMusic(string id) => Has(id, "music.yout", "cinhimbnkk", "youtube-music", "youtubemusic", "youtube music", "ytmdesktop");
    static bool IsBrowser(string id) => IsYouTubeMusic(id) || Has(id, "Chrome", "MSEdge", "Firefox", "308046B0AF4A39CB", "Brave", "Opera", "Vivaldi", "Chromium");
    /// <summary>In an ordinary tab only the window's caption says that it is YouTube Music. Once seen, it counts until another player takes over.</summary>
    void FindYouTubeMusic()
    {
        string id = watched?.SourceAppUserModelId ?? ""; if (id == "") return; if (youTubeMusicIn != "" && youTubeMusicIn != id) youTubeMusicIn = "";
        if (youTubeMusicIn == id || !IsBrowser(id)) return; if (IsYouTubeMusic(id)) { youTubeMusicIn = id; return; }
        if ((DateTime.UtcNow - soughtYouTubeMusic).TotalSeconds < 2) return; soughtYouTubeMusic = DateTime.UtcNow;
        EnumWindows((window, _) =>
        {
            caption.Clear(); if (!IsWindowVisible(window) || GetWindowText(window, caption, 512) == 0) return true; string text = caption.ToString();
            if (!text.Contains("YouTube Music", StringComparison.Ordinal) || title != "" && !text.Contains(title, StringComparison.OrdinalIgnoreCase)) return true;
            youTubeMusicIn = id; return false;
        }, IntPtr.Zero);
    }
    /// <summary>YouTube Music reports its adverts like songs, but without an album. Nothing this short in a browser is worth asking the lyric sites about.</summary>
    static bool ShortClip(string id, string album, double length) => IsBrowser(id) && album == "" && length is > 0 and <= 65;
    static Cue[] ParseYrc(string text) =>
        Regex.Matches(text, @"(?m)^\[(\d{1,9}),\d+\](.*)$")
            .Select(m => new Cue(int.Parse(m.Groups[1].Value) / 1000.0,
                Regex.Replace(m.Groups[2].Value, @"\(\d+,\d+,\d+\)", "").Trim(),
                Regex.Matches(m.Groups[2].Value, @"\((\d{1,9}),\d+,\d+\)(.*?)(?=\(\d+,\d+,\d+\)|$)")
                    .Select(w => new Word(int.Parse(w.Groups[1].Value) / 1000d, w.Groups[2].Value)).ToArray()))
            .Where(x => x.Text.Length > 0).OrderBy(x => x.Time).ToArray();

    static async Task<JsonElement> Fetch(string url, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (request.RequestUri!.Host == "music.163.com") request.Headers.Referrer = new Uri("https://music.163.com/");
        using var response = await http.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsByteArrayAsync(token));
    }

    static Cue[] LibraryRows(JsonElement data, Track track)
    {
        var rows = data.ValueKind == JsonValueKind.Array ? data.EnumerateArray().ToArray() : new[] { data };
        return rows.Where(x => x.TryGetProperty("syncedLyrics", out var l) && l.ValueKind == JsonValueKind.String &&
            Matches(track, x.GetProperty("trackName").GetString() ?? "", x.GetProperty("artistName").GetString() ?? "", x.GetProperty("duration").GetDouble()))
            .OrderBy(x => Math.Abs(x.GetProperty("duration").GetDouble() - track.Duration))
            .Select(x => Parse(x.GetProperty("syncedLyrics").GetString()!)).FirstOrDefault(x => x.Length > 0) ?? [];
    }
    static async Task<Cue[]> Library(Track track, CancellationToken token)
    {
        string fields = "track_name=" + Uri.EscapeDataString(track.Title);
        if (track.Artist != "") fields += "&artist_name=" + Uri.EscapeDataString(track.Artist);
        if (track.Duration > 0 && track.Artist != "")
        {
            try
            {
                var direct = await Fetch("https://lrclib.net/api/get?" + fields + "&duration=" + (int)Math.Round(track.Duration), token);
                var lines = LibraryRows(direct, track);
                if (lines.Length > 0) return lines;
            }
            catch (HttpRequestException e) when ((int?)e.StatusCode is 400 or 404) { }
        }
        return LibraryRows(await Fetch("https://lrclib.net/api/search?" + fields, token), track);
    }

    // ---- saved lyrics --------------------------------------------------------------------------------------------
    record Saved(string Title, string Artist, double Duration, Cue[] Cues);
    static readonly string LyricsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaLyrics", "lyrics");
    static string SavedPath(string folder, Track track) =>
        Path.Combine(folder, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(NormalizeName(track.Title) + "|" + NormalizeName(track.Artist))))[..32] + ".json");
    /// <summary>Lyrics found once are kept on this PC, so the song works again offline or on a network that blocks the lyric sites.</summary>
    static void Keep(string folder, Track track, Cue[] rows)
    {
        // Without a length the match may belong to another version of the song.
        if (track.Duration <= 0 || rows.Length == 0) return;
        try
        {
            Directory.CreateDirectory(folder);
            string path = SavedPath(folder, track), draft = path + ".tmp";
            File.WriteAllText(draft, JsonSerializer.Serialize(new Saved(track.Title, track.Artist, track.Duration, rows))); File.Move(draft, path, true);
            foreach (var old in new DirectoryInfo(folder).GetFiles("*.json").OrderByDescending(x => x.LastWriteTimeUtc).Skip(3000)) old.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* The lyrics still show; they are just not kept. */ }
    }
    static Cue[] Recall(string folder, Track track)
    {
        try
        {
            var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(SavedPath(folder, track)));
            return saved?.Cues is { } rows && rows.All(x => x?.Text != null) && Matches(track, saved.Title, saved.Artist, saved.Duration) ? rows : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }
    static int SavedCount() { try { return Directory.GetFiles(LyricsFolder, "*.json").Length; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; } }
    static void ForgetSaved()
    {
        try { foreach (var file in Directory.GetFiles(LyricsFolder, "*.json")) File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
    /// <summary>Moving from a network that blocks the sites to one that doesn't should not need a restart.</summary>
    void NetworkChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(async () =>
    {
        await Task.Delay(3000);
        if (online && !exiting && pending == null && cues.Length == 0 && title != "" && !local && !clock.IsRunning) Lookup();
    }));

    static long[] SongIds(JsonElement data, Track track)
    {
        if (data.GetProperty("code").GetInt32() != 200) throw new HttpRequestException();
        if (!data.GetProperty("result").TryGetProperty("songs", out var songs)) return [];
        return songs.EnumerateArray().Where(x => x.GetProperty("artists").EnumerateArray().Any(a =>
            Matches(track, x.GetProperty("name").GetString() ?? "", a.GetProperty("name").GetString() ?? "", x.GetProperty("duration").GetDouble() / 1000)))
            .OrderBy(x => Math.Abs(x.GetProperty("duration").GetDouble() / 1000 - track.Duration))
            .Take(3).Select(x => x.GetProperty("id").GetInt64()).ToArray();
    }
    static async Task<Cue[]> NetEase(Track track, CancellationToken token)
    {
        const string api = "https://music.163.com/api/";
        var search = await Fetch(api + "search/get?s=" + Uri.EscapeDataString((track.Title + " " + track.Artist).Trim()) + "&type=1&limit=30&offset=0", token);
        foreach (long id in SongIds(search, track))
        {
            var data = await Fetch(api + "song/lyric/v1?id=" + id + "&cp=false&lv=0&kv=0&tv=0&rv=0&yv=0&ytv=0&yrv=0", token);
            foreach (string format in new[] { "yrc", "lrc" })
            {
                if (!data.TryGetProperty(format, out var group) || group.ValueKind != JsonValueKind.Object ||
                   !group.TryGetProperty("lyric", out var value) || value.ValueKind != JsonValueKind.String) continue;
                var rows = format == "yrc" ? ParseYrc(value.GetString()!) : Parse(value.GetString()!);
                if (rows.Length > 0) return rows;
            }
        }
        return [];
    }

    const string Blocked = "blocked by this network", NetworkBlocks = "This network blocks the lyric sites";
    async void Lookup()
    {
        int id = ++version;
        detail = "";
        if (title == "") { message = "Play a song to get started"; return; }
        pending?.Cancel();
        if (Recall(LyricsFolder, new Track(title, artist, duration)) is { Length: > 0 } known) { cues = known; return; }
        string player = watched?.SourceAppUserModelId ?? ""; if (ShortClip(player, album, duration)) { cues = []; message = "Waiting for the song"; detail = "This looks like an advert or a short clip."; return; }
        if (!online) { message = "Open an LRC file or turn on lookup"; return; }
        using var source = new CancellationTokenSource();
        pending = source;
        var track = new Track(title, artist, duration); var asked = Asked(track, IsBrowser(player));
        message = "Finding synced lyrics…";
        string[] status = new string[2];
        try
        {
            for (int i = 0; i < 2; i++)
            {
                detail = i == 0 ? "Checking LRCLIB" : "Checking NetEase";
                try
                {
                    Cue[] rows = [];
                    foreach (var ask in asked) { rows = await (i == 0 ? Library(ask, source.Token) : NetEase(ask, source.Token)); if (id != version) return; if (rows.Length > 0) break; }
                    if (rows.Length > 0) { cues = rows; Keep(LyricsFolder, track, rows); return; }
                    status[i] = "no timed match";
                }
                catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.SecureConnectionError)
                {
                    status[i] = Blocked;
                }
                catch (OperationCanceledException) { status[i] = "timed out"; }
                catch (Exception) { status[i] = "unavailable"; }
                if (id != version || source.IsCancellationRequested) return;
            }
            cues = [];
            message = status.All(x => x == Blocked) ? NetworkBlocks : "No synced lyrics available";
            detail = $"LRCLIB: {status[0]}  ·  NetEase: {status[1]}  ·  Open LRC";
        }
        finally { if (pending == source) pending = null; }
    }

    /// <summary>Asks the lyric sites for songs named the way YouTube Music and Spotify name them. Run by the release build, whose network does not block the sites.</summary>
    static async Task<string> TryLookups()
    {
        var report = new System.Text.StringBuilder();
        foreach (var (name, by, length) in new[] { ("Everybody Wants To Rule The World", "Tears For Fears", 251d), ("Together Forever", "Rick Astley", 206), ("Under Pressure (Remastered 2011)", "Queen & David Bowie", 249), ("Titanium (feat. Sia)", "David Guetta", 245), ("Rick Astley - Never Gonna Give You Up (Official Video)", "RickAstleyVEVO", 213), ("Make This Your Best Summer Yet", "FNB SA", 30) })
        {
            var asked = Asked(new Track(name, by, length), true); string line = name + " | " + by + ":";
            foreach (var (site, ask) in new (string, Func<Track, CancellationToken, Task<Cue[]>>)[] { ("LRCLIB", Library), ("NetEase", NetEase) })
            {
                string found = "none";
                try { using var limit = new CancellationTokenSource(25000); foreach (var x in asked) if (await ask(x, limit.Token) is { Length: > 0 } rows) { found = rows.Length + " lines"; break; } }
                catch (Exception e) { found = e.GetType().Name; }
                line += $" {site} {found};";
            }
            report.AppendLine(line);
        }
        return report.ToString();
    }
    static bool TestNames()
    {
        bool Bare(string a, string b) => BareTitle(a) == b;
        return Bare("Sorry (feat. A, B & C)", "Sorry") && Bare("Song (Official Music Video)", "Song") && Bare("Song [Official Video HD]", "Song") && Bare("Song (Lyrics)", "Song") && Bare("Song - Remastered 2011", "Song") && Bare("Song (2011 Remaster)", "Song") &&
            Bare("Song (Remix)", "Song (Remix)") && Bare("Song (Live)", "Song (Live)") && Bare("(Official Video)", "(Official Video)") && Bare("Video Games", "Video Games") && Bare("Stay With Me", "Stay With Me") &&
            Matches(new("Song (feat. B)", "A, B & C", 200), "Song", "A", 202) && Matches(new("Song", "Simon & Garfunkel", 200), "Song", "Simon & Garfunkel", 200) && !Matches(new("Song", "A", 200), "Song (Remix)", "A", 200) && !Matches(new("Song", "A & B", 200), "Song", "C & D", 200) &&
            Asked(new("Rick Astley - Never Gonna Give You Up (Official Video)", "RickAstleyVEVO", 213), true).Contains(new Track("Never Gonna Give You Up", "Rick Astley", 213)) && Asked(new("Song - Live", "A", 200), false).Length == 1 &&
            ShortClip("Chrome", "", 30) && !ShortClip("Chrome", "Album", 30) && !ShortClip("Chrome", "", 200) && !ShortClip("Spotify.exe", "", 30) &&
            Follows("", "x") && Follows("Spotify", "Spotify.exe") && !Follows("Spotify", "Chrome") && Follows(YouTubeMusic, "MSEdge") && !Follows(YouTubeMusic, "vlc.exe") && Follows("vlc.exe", "vlc.exe") &&
            IsYouTubeMusic("Chrome.music.youtcom_/watch.prof.Default") && !IsYouTubeMusic("Chrome") && IsBrowser("Chrome") && !IsBrowser("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify");
    }

    static bool TestProviders()
    {
        if (!TestNames()) return false;
        var t = new Track("Test", "Artist", 180);
        var lib = JsonSerializer.Deserialize<JsonElement>("""[{"trackName":"Test","artistName":"Artist","duration":181,"syncedLyrics":"[00:01]sample"}]""");
        var net = JsonSerializer.Deserialize<JsonElement>("""{"code":200,"result":{"songs":[{"name":"Test","artists":[{"name":"Artist"}],"duration":180000,"id":22}]}}""");
        var yrc = ParseYrc("[1000,900](1000,400,0)one (1400,500,0)two");
        string folder = Path.Combine(Path.GetTempPath(), "luma-lyrics-" + Guid.NewGuid());
        try
        {
            Keep(folder, t, yrc); Keep(folder, new Track("Unsure", "Artist", 0), yrc);
            if (Recall(folder, t) is not [{ Time: 1, Text: "one two", Words: [_, { Start: 1.4 }] }] || Recall(folder, t with { Duration = 205 }).Length != 0 || Recall(folder, t with { Artist = "Other" }).Length != 0 || Directory.GetFiles(folder).Length != 1) return false;
            File.WriteAllText(SavedPath(folder, t), "{"); if (Recall(folder, t).Length != 0) return false;
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        return LibraryRows(lib, t).Single().Time == 1 && SongIds(net, t).Single() == 22 &&
            !Matches(t, "Test", "Artist", 205) && !Matches(t, "Test", "Other", 180) &&
            yrc.Single() is { Time: 1, Text: "one two", Words.Length: 2 } && yrc[0].Words![1].Start == 1.4;
    }
}
