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
        NormalizeName(name) == NormalizeName(track.Title) &&
        (track.Artist == "" || NormalizeName(artist) == NormalizeName(track.Artist) ||
         Regex.Split(track.Artist, @"[,;]| feat\. ", RegexOptions.IgnoreCase).Any(a => NormalizeName(a) == NormalizeName(artist))) &&
        (track.Duration <= 0 || Math.Abs(track.Duration - length) <= 5);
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
        if (!online) { message = "Open an LRC file or turn on lookup"; return; }
        using var source = new CancellationTokenSource();
        pending = source;
        var track = new Track(title, artist, duration);
        message = "Finding synced lyrics…";
        string[] status = new string[2];
        try
        {
            for (int i = 0; i < 2; i++)
            {
                detail = i == 0 ? "Checking LRCLIB" : "Checking NetEase";
                try
                {
                    var rows = await (i == 0 ? Library(track, source.Token) : NetEase(track, source.Token));
                    if (id != version) return;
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

    static bool TestProviders()
    {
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
