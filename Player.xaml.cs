using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Media.Control;
using Microsoft.Win32;
namespace Luma;

public partial class Player : Window
{
    record Cue(double Time, string Text, Word[]? Words = null);
    record Word(double Start, string Text);
    static Cue[] Parse(string data)
    {
        var offset = Regex.Match(data, @"\[offset:([+-]?\d+)\]", RegexOptions.IgnoreCase);
        double.TryParse(offset.Groups[1].Value, out var ms);
        var stamp = new Regex(@"\[(\d{1,4}):([0-5]\d(?:[.:]\d{1,3})?)\]");
        Cue Build(double at, string line)
        {
            var marks = Regex.Matches(line, @"<(\d{1,4}):([0-5]\d(?:\.\d{1,3})?)>([^<]*)");
            if (marks.Count == 0) return new Cue(at, line);
            var parts = marks.Select(m => new Word(60 * int.Parse(m.Groups[1].Value) + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) - ms / 1000, m.Groups[3].Value))
                .Where(x => x.Text.Length > 0).ToArray();
            return new Cue(at, Regex.Replace(line, @"<\d{1,4}:[0-5]\d(?:\.\d{1,3})?>", "").Trim(), marks[0].Index == 0 ? parts : null);
        }
        return data.Split('\n').SelectMany(row => stamp.Matches(row).Select(m => Build(
            60 * int.Parse(m.Groups[1].Value) + double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture) - ms / 1000,
            stamp.Replace(row, "").Trim()))).OrderBy(c => c.Time).ToArray();
    }
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 4000000 };
    GlobalSystemMediaTransportControlsSessionManager? manager;
    readonly Stopwatch clock = new();
    Cue[] cues = [];
    bool busy, local;
    bool online => prefs.Online;
    int version, tick;
    double seconds, duration, shift;
    string title = "", artist = "", message = "Play a song to get started";
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application();
        var p = new Player();
        if (args.Contains("--health")) return args.SkipWhile(x => x != "--health").Skip(1).FirstOrDefault() is { } expected && expected != Current.ToString() ? 7 : p.Content == null ? 8 : 0;
        if (args.Contains("--desktop-test")) return p.DesktopTest();
        if (args.Contains("--gallery")) { p.GalleryTest(); return 0; }
        if (args.Contains("--motion")) { p.MotionTest(args.SkipWhile(x => x != "--motion").Skip(1).ToArray()); return 0; }
        if (args.Contains("--render")) { p.RenderSamples(); return 0; }
        if (args.Contains("--probe"))
        {
            p.Loaded += async (_, _) =>
            {
                p.timer.Stop(); p.prefs.Online = false;
                await p.Poll(); if (p.details != null) await p.details;
                app.Shutdown(p.manager == null ? 3 : p.title == "" ? 4 : 0);
            };
            p.Opacity = 0;
            return app.Run(p);
        }
        if (args.Contains("--lookup")) { File.WriteAllText(args.SkipWhile(x => x != "--lookup").Skip(1).FirstOrDefault() ?? "lookup.txt", Task.Run(TryLookups).Result); return 0; }
        if (args.Contains("--test"))
        {
            if (!TestProviders()) return 5;
            if (!TestUpdates()) return 9;
            if (!TestPace()) return 10;
            if (!TestLooks() || !TestCode()) return 11;
            if (p.TestDrawing() is { Length: > 0 } wrong) { File.WriteAllText("drawing.log", wrong); return 13; }
            if (!Emoji.Test()) return 12;
            var enhanced = Parse("[00:01]<00:01.0>first <00:02.25>second<00:03.0>").Single();
            if (enhanced.Text != "first second" || enhanced.Words?.Length != 2 || enhanced.Words[1].Start != 2.25) return 6;
            var rows = Parse("[offset:+100]\n[00:03.25][00:05.000]Two\n[00:00.10]One");
            if (rows.Length != 3 || rows[0].Text != "One" || Math.Abs(rows[1].Time - 3.15) > .001) return 1;
            p.Show(); p.PreviewSong(null!, null!); p.clock.Stop(); p.seconds = 4; p.Draw();
            bool ok = p.Line.Text == "Watch the words move with the beat" && p.Next.Text == "Keep the music close";
            p.Fold(null!, null!); p.Fold(null!, null!); p.Close(); return ok ? 0 : 2;
        }
        if (!FirstCopy(args.Contains("--updated"))) return 0;
        // Anything unforeseen is written down and the music goes on. Something that keeps failing without a break still ends the app, rather than leaving it stuck.
        reporting = true; app.DispatcherUnhandledException += (_, e) => { Report(e.Exception); if ((DateTime.UtcNow - faultsFrom).TotalSeconds > 10) { faultsFrom = DateTime.UtcNow; faults = 0; } e.Handled = ++faults < 50; };
        Emoji.Warm(); p.StartDesktop(); p.StartUpdates(); p.AnswerKnocks();
        // The floating player stays unopened until it is asked for. Hiding it while Windows was still showing it left an empty window behind.
        app.MainWindow = p; app.Startup += (_, _) => { p.Draw(); p.timer.Start(); p.Apply(true); p.OpenShell(); };
        int code = app.Run(); p.FinishUpdate(); return code;
    }
    static bool reporting; static int faults; static DateTime faultsFrom, reported;
    /// <summary>Keeps the last problem in a file beside the settings, on this PC only.</summary>
    internal static void Report(Exception e)
    {
        if (!reporting || (DateTime.UtcNow - reported).TotalSeconds < 5) return; reported = DateTime.UtcNow;
        try { var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaLyrics"); Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "last-problem.txt"), $"Luma {Current}, {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{e}"); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
    public Player()
    {
        InitializeComponent(); FontFamily = Shape.Sans;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("LumaLyrics/" + Current);
        timer.Tick += async (_, _) => { Draw(); if (clock.IsRunning || busy) return;
            string shown = spotifyTitle; SpotifyPaused();
            if (tick++ % 5 == 0 || shown != spotifyTitle) await Poll();
        };
        Loaded += (_, _) => { Draw(); timer.Start(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
    async Task Poll()
    {
        busy = true;
        try
        {
            manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            string chosen = prefs.Follow ??= ""; var listed = manager.GetSessions().Where(x => Follows(chosen, x.SourceAppUserModelId)).ToArray();
            var session = listed.Where(x => x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing).OrderByDescending(x => IsSpotify(x.SourceAppUserModelId) ? 2 : IsYouTubeMusic(x.SourceAppUserModelId) ? 1 : 0).FirstOrDefault();
            if (session == null && !clock.IsRunning && watched is { } last && IsBrowser(last.SourceAppUserModelId) && Follows(chosen, last.SourceAppUserModelId) && !manager.GetSessions().Any(x => x.SourceAppUserModelId == last.SourceAppUserModelId))
            {
                // Between two songs a browser leaves Windows' list for a second and comes back as a new entry.
                if (Holding()) return;
            }
            session ??= manager.GetCurrentSession() is { } current && Follows(chosen, current.SourceAppUserModelId) ? current : listed.FirstOrDefault();
            if (session == null)
            {
                playing = changing = false; watched = null; lost = null; began = heldSince = resumed = null;
                if (!clock.IsRunning) { if (title != "") { Reset(); Cover.Background = null; } title = artist = ""; seconds = duration = 0; message = "Play a song to get started"; }
                return;
            }
            Watch(session); FindYouTubeMusic();
            if (clock.IsRunning) return;
            // The position is read on its own, so a slow answer about the song never holds up the lyrics.
            var time = session.GetTimelineProperties();
            // On its way out the entry is still listed for a moment, with nothing in it.
            if (duration > 0 && IsBrowser(session.SourceAppUserModelId) && time.LastUpdatedTime.Year < 2000 && Holding()) return;
            var state = session.GetPlaybackInfo();
            double length = time.EndTime.TotalSeconds, at = time.Position.TotalSeconds;
            bool moving = playing;
            playing = state.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (playing)
                at += Since(time) * (state.PlaybackRate ?? 1);
            if (details == null || details.IsCompleted) details = Details(session);
            var paused = SpotifyPaused();
            if (paused == true)
            {
                // Hold still, unless the position was moved while paused.
                if (heldSince == null) { heldSince = DateTimeOffset.Now; heldAt = began != null || moving ? seconds + sincePoll.Elapsed.TotalSeconds : time.Position.TotalSeconds; }
                else if (time.LastUpdatedTime > heldSince) heldAt = time.Position.TotalSeconds;
                resumed = null; playing = false; at = heldAt;
            }
            else
            {
                if (heldSince != null) { heldSince = null; resumed = paused == false ? DateTimeOffset.Now : null; }
                if (paused == false && !playing) { playing = true; at += Since(time); }
                if (resumed is { } from && time.LastUpdatedTime < from) at = heldAt + (DateTimeOffset.Now - from).TotalSeconds; else resumed = null;
            }
            if (began is { } start)
            {
                // Until the new position arrives, count from the moment the song changed.
                if (paused == true || resumed != null) began = start = DateTimeOffset.Now.AddSeconds(-at);
                double since = (DateTimeOffset.Now - start).TotalSeconds;
                if (time.LastUpdatedTime < start.AddSeconds(-1))
                {
                    // The old position is never right for the new song, however long Spotify takes (nine seconds has been seen).
                    seconds = playing ? since : seconds; duration = 0; sincePoll.Restart();
                    if (since > 3 && !guessed) { guessed = true; Lookup(); }
                    return;
                }
                began = null; duration = length; seconds = duration > 0 ? Math.Min(at, duration) : at; sincePoll.Restart(); Lookup(); return;
            }
            // A new length and a restart mean the next song has begun, so the old lyrics must not carry on over it.
            bool next = title != "" && !local && !changing && Math.Abs(length - duration) > (IsSpotify(session.SourceAppUserModelId) ? .5 : 2) && duration > 0 && at < 5, named = sinceTitle.Elapsed.TotalSeconds < 5;
            if (at < 5 && seconds - at > 2) sinceRestart.Restart();
            duration = length; seconds = duration > 0 ? Math.Min(at, duration) : at; sincePoll.Restart();
            // When the name arrived before the length, look it up again with the right length.
            if (next) { Reset(); if (named) Lookup(); else { changing = true; sinceChange.Restart(); message = "Next song"; } }
        }
        catch (Exception) { manager = null; watched = null; if (cues.Length == 0) message = "Waiting for Windows media controls"; }
        finally { busy = false; }
        if (again) { again = false; await Poll(); }
    }
    GlobalSystemMediaTransportControlsSession? watched; bool again, changing; Task? details; DateTime? lost; DateTimeOffset? began; bool guessed; DateTimeOffset? heldSince, resumed; double heldAt; string titledBy = "";
    readonly Stopwatch sinceTitle = Stopwatch.StartNew(), sinceChange = new(), sinceRestart = new();
    static double Since(GlobalSystemMediaTransportControlsSessionTimelineProperties time) => time.LastUpdatedTime.Year < 2000 ? 0 : Math.Max(0, (DateTimeOffset.Now - time.LastUpdatedTime).TotalSeconds);
    /// <summary>Keeps the lyrics where they are for up to three seconds while a browser is between two songs.</summary>
    bool Holding()
    {
        if (lost == null) { lost = DateTime.UtcNow; if (playing) seconds += sincePoll.Elapsed.TotalSeconds; if (duration > 0) seconds = Math.Min(seconds, duration); sincePoll.Restart(); playing = false; }
        return (DateTime.UtcNow - lost.Value).TotalSeconds < 3;
    }
    async Task Details(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (clock.IsRunning || watched?.SourceAppUserModelId != session.SourceAppUserModelId) return;
            if (props.Title == "" && IsBrowser(session.SourceAppUserModelId)) return;
            // Two versions of a song can share a name, so after a while the same name counts as the new song.
            if (props.Title == title && props.Artist == artist && !(changing && sinceChange.Elapsed.TotalSeconds > 15)) return;
            bool waiting = local && title == "";
            // Sometimes the position restarts before the name changes; then it already belongs to the new song.
            bool restarted = sinceRestart.IsRunning && sinceRestart.Elapsed.TotalSeconds < 12 && sinceRestart.Elapsed < sinceTitle.Elapsed;
            // After a skip Spotify names the new song at once but reports its position and length seconds later. Browsers send all of it together, once.
            bool prompt = !IsSpotify(session.SourceAppUserModelId), early = !prompt && title != "" && titledBy == session.SourceAppUserModelId && playing && !changing && (began != null || !restarted) && !waiting;
            resumed = null; heldAt = 0;
            title = props.Title; artist = props.Artist; album = props.AlbumTitle ?? ""; changing = false; sinceTitle.Restart(); titledBy = session.SourceAppUserModelId;
            if (prompt)
            {
                // The length was read before the name was, so it may still be the previous song's.
                var time = session.GetTimelineProperties(); var state = session.GetPlaybackInfo(); duration = time.EndTime.TotalSeconds; seconds = time.Position.TotalSeconds;
                if (state.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) seconds += Since(time) * (state.PlaybackRate ?? 1);
                if (duration > 0) seconds = Math.Min(seconds, duration); sincePoll.Restart();
            }
            if (early) { Reset(); guessed = false; began = DateTimeOffset.Now.AddSeconds(-.5); seconds = .5; duration = 0; sincePoll.Restart(); message = "Next song"; }
            else if (!waiting) { began = null; Reset(); Lookup(); }
            LoadCover(props); Draw();
        }
        catch (Exception) { /* The next check asks again. */ }
    }
    /// <summary>Follows play, pause, seek and song changes as Windows reports them. The timer stays as a fallback.</summary>
    void Watch(GlobalSystemMediaTransportControlsSession session)
    {
        if (watched?.SourceAppUserModelId == session.SourceAppUserModelId && lost == null) return; lost = null;
        if (watched != null) { watched.PlaybackInfoChanged -= Changed; watched.TimelinePropertiesChanged -= Changed; watched.MediaPropertiesChanged -= Changed; }
        watched = session;
        session.PlaybackInfoChanged += Changed; session.TimelinePropertiesChanged += Changed; session.MediaPropertiesChanged += Changed;
    }
    void Changed(GlobalSystemMediaTransportControlsSession sender, object e) => Dispatcher.BeginInvoke(DispatcherPriority.Normal, async () =>
    {
        if (sender.SourceAppUserModelId != watched?.SourceAppUserModelId || clock.IsRunning) return;
        if (busy) again = true; else await Poll();
        Draw(); Pace();
    });
    void Reset() { pending?.Cancel(); version++; local = false; cues = []; shift = prefs.Remember ? prefs.Offset : 0; art = null; }
    void PreviewSong(object sender, RoutedEventArgs e)
    {
        Reset(); Cover.Background = null; coverScene = null; RefreshBackdrops();
        if (clock.IsRunning) { clock.Reset(); title = artist = ""; Demo.Content = "Try a demo"; message = "Waiting for music"; tick = 0; return; }
        title = "First light"; artist = "Luma demo"; duration = 16;
        cues = Parse("[00:00]A little light across the room\n[00:04]Watch the words move with the beat\n[00:08]Keep the music close\n[00:12]Let the morning find us here");
        clock.Restart(); Demo.Content = "Back to live";
    }
    void Import(object sender, RoutedEventArgs e)
    {
        var file = new OpenFileDialog { Filter = "Timed lyrics|*.lrc;*.yrc" };
        if (file.ShowDialog(studio ?? this) != true) return;
        try
        {
            var raw = File.ReadAllText(file.FileName);
            var rows = Parse(raw); if (rows.Length == 0) rows = ParseYrc(raw);
            if (rows.Length == 0) throw new InvalidDataException();
            if (clock.IsRunning) PreviewSong(sender, e);
            Reset(); local = true; cues = rows; Keep(LyricsFolder, new Track(title, artist, title == "" ? 0 : duration), rows);
        }
        catch (Exception) { MessageBox.Show(studio ?? this, "Choose a readable LRC file with timestamps like [00:12.50]."); }
    }
    void Online(object sender, RoutedEventArgs e) { SetOnline(!online); if (tab == 4) RefreshStudio(); }
    void SetOnline(bool on)
    {
        if (on == online) return;
        pending?.Cancel(); prefs.Online = on; version++;
        if (desktop) { saveTimer.Stop(); saveTimer.Start(); }
        if (!clock.IsRunning && !local) { cues = []; Lookup(); }
        Draw();
    }
    void Drag(object s, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    void Minimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Quit(object s, RoutedEventArgs e) => Close();
}
