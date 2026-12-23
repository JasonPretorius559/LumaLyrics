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
    bool online, busy, local;
    int version, tick;
    double seconds, duration, shift;
    string title = "", artist = "", message = "Play a song to get started";
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application();
        var p = new Player();
        if (args.Contains("--desktop-test")) return p.DesktopTest();
        if (args.Contains("--gallery")) { p.GalleryTest(); return 0; }
        if (args.Contains("--render")) { p.RenderSamples(); return 0; }
        if (args.Contains("--probe"))
        {
            p.Loaded += async (_, _) =>
            {
                p.timer.Stop();
                await p.Poll();
                app.Shutdown(p.manager == null ? 3 : p.title == "" ? 4 : 0);
            };
            p.Opacity = 0;
            return app.Run(p);
        }
        if (args.Contains("--test"))
        {
            if (!TestProviders()) return 5;
            var enhanced = Parse("[00:01]<00:01.0>first <00:02.25>second<00:03.0>").Single();
            if (enhanced.Text != "first second" || enhanced.Words?.Length != 2 || enhanced.Words[1].Start != 2.25) return 6;
            var rows = Parse("[offset:+100]\n[00:03.25][00:05.000]Two\n[00:00.10]One");
            if (rows.Length != 3 || rows[0].Text != "One" || Math.Abs(rows[1].Time - 3.15) > .001) return 1;
            p.Show(); p.PreviewSong(null!, null!); p.clock.Stop(); p.seconds = 4; p.Draw();
            bool ok = p.Line.Text == "Watch the words move with the beat" && p.Next.Text == "Keep the music close";
            p.Fold(null!, null!); p.Fold(null!, null!); p.Close(); return ok ? 0 : 2;
        }
        p.StartDesktop();
        p.Loaded += (_, _) => p.Options(p, new RoutedEventArgs());
        return app.Run(p);
    }
    public Player()
    {
        InitializeComponent();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("LumaLyrics/1.0");
        timer.Tick += async (_, _) => { Draw(); if (!clock.IsRunning && !busy && tick++ % 5 == 0) await Poll(); };
        Loaded += (_, _) => { Draw(); timer.Start(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
    async Task Poll()
    {
        busy = true;
        try
        {
            manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = manager.GetSessions().Where(x => x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing).OrderByDescending(x => x.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase)).FirstOrDefault() ?? manager.GetCurrentSession();
            if (session == null)
            {
                playing = false;
                if (!clock.IsRunning) { if (title != "") { Reset(); Cover.Background = null; } title = artist = ""; seconds = duration = 0; message = "Play a song to get started"; }
                return;
            }
            var props = await session.TryGetMediaPropertiesAsync();
            if (clock.IsRunning) return;
            var time = session.GetTimelineProperties();
            var state = session.GetPlaybackInfo();
            duration = time.EndTime.TotalSeconds;
            seconds = time.Position.TotalSeconds; sincePoll.Restart();
            playing = state.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (playing)
                seconds += Math.Max(0, (DateTimeOffset.Now - time.LastUpdatedTime).TotalSeconds) * (state.PlaybackRate ?? 1);
            if (duration > 0) seconds = Math.Min(seconds, duration);
            if (props.Title != title || props.Artist != artist)
            {
                bool waiting = local && title == "";
                title = props.Title; artist = props.Artist;
                if (!waiting) { Reset(); Lookup(); }
                LoadCover(props);
            }
        }
        catch (Exception) { manager = null; if (cues.Length == 0) message = "Waiting for Windows media controls"; }
        finally { busy = false; }
    }
    void Reset() { pending?.Cancel(); version++; local = false; cues = []; shift = prefs.Remember ? prefs.Offset : 0; art = null; }
    void PreviewSong(object sender, RoutedEventArgs e)
    {
        Reset(); Cover.Background = null;
        if (clock.IsRunning) { clock.Reset(); title = artist = ""; Demo.Content = "Preview"; message = "Waiting for music"; tick = 0; return; }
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
            Reset(); local = true; cues = rows;
        }
        catch (Exception) { MessageBox.Show(studio ?? this, "Choose a readable LRC file with timestamps like [00:12.50]."); }
    }
    void Online(object sender, RoutedEventArgs e)
    {
        if (!online && MessageBox.Show(studio ?? this, "Send the current and upcoming media titles and artists to LRCLIB and NetEase for synced lyrics until you turn this off or close Luma? This may include browser media.", "Online lookup", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        pending?.Cancel(); online = !online; Net.Content = online ? "Online  ·  On" : "Find lyrics"; version++;
        if (!clock.IsRunning && !local) { cues = []; Lookup(); }
    }
    void Drag(object s, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    void Minimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Quit(object s, RoutedEventArgs e) => Close();
}
