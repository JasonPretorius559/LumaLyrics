using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Luma;

public partial class Player
{
    sealed class Preferences
    {
        /// <summary>Which generation of looks the names belong to. Files from before version 2 have none.</summary>
        public int Design { get; set; }
        public string Style { get; set; } = "Lines";
        public string Font { get; set; } = "Auto";
        public string Theme { get; set; } = "Cybersigil";
        public string Text { get; set; } = "#FFFFFF";
        public string Accent { get; set; } = "#FFFFFF";
        public string Secondary { get; set; } = "#D3DDE1";
        public bool Auto { get; set; }
        public bool Bold { get; set; } = true;
        public bool Italic { get; set; }
        public bool Shadow { get; set; }
        public bool Words { get; set; } = true;
        public bool Context { get; set; } = true;
        public bool Motion { get; set; } = true;
        public bool Remember { get; set; }
        public bool Above { get; set; } = true;
        public bool Awake { get; set; }
        public bool Show { get; set; } = true;
        public bool Overlay { get; set; }
        public bool Online { get; set; } = true;
        public bool AutoUpdate { get; set; } = true;
        public int Smoothness { get; set; }
        public bool HidePaused { get; set; }
        public bool Wallpaper { get; set; }
        public int Backdrop { get; set; }
        public string Picture { get; set; } = "";
        /// <summary>The player to follow: nothing for whichever is playing, "Spotify", "YouTube Music", or the name Windows has for another one.</summary>
        public string Follow { get; set; } = "";
        public bool TrayTold { get; set; }
        public string Fill { get; set; } = "#17151F";
        public bool IdleStart { get; set; }
        public double IdleMinutes { get; set; } = 5;
        public bool LockAfter { get; set; } = true;
        public bool Emoji { get; set; } = true;
        public bool LockKey { get; set; } = true;
        public int Align { get; set; }
        public double Size { get; set; } = 34;
        public double Opacity { get; set; } = 100;
        public double X { get; set; } = 50;
        public double Y { get; set; } = 84;
        public double Width { get; set; } = 60;
        public double Offset { get; set; }
        public HashSet<string> Disabled { get; set; } = [];
        public HashSet<string> Pinned { get; set; } = ["Lines", "Sweep", "Tide"];
    }
    string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaLyrics", "settings.json");
    Preferences prefs = new();
    readonly Stopwatch sincePoll = Stopwatch.StartNew();
    bool playing, desktop, held;
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    bool drawing; TimeSpan lastFrame;
    readonly Dictionary<string, Window> mirrors = new();
    Forms.NotifyIcon? tray;
    Brush? art;
    readonly Dictionary<string, Brush> colors = new();
    Brush Brush(string hex)
    {
        if (!colors.TryGetValue(hex, out var b))
        {
            b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze(); colors[hex] = b;
        }
        return b;
    }
    (Brush, Brush, Brush) Inks() => (Brush(prefs.Text), prefs.Auto && art != null ? art : Brush(prefs.Accent), Brush(prefs.Secondary));
    static Brush Palette(BitmapSource bitmap)
    {
        var src = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var buf = new byte[src.PixelWidth * src.PixelHeight * 4];
        src.CopyPixels(buf, src.PixelWidth * 4, 0);
        var pixels = Enumerable.Range(0, buf.Length / 4).Select(i => System.Drawing.Color.FromArgb(buf[i * 4 + 2], buf[i * 4 + 1], buf[i * 4]));
        var color = pixels.GroupBy(c => (c.R / 40, c.G / 40, c.B / 40)).MaxBy(g => g.Count() * (.08 + g.First().GetSaturation()) * (.2 + g.First().GetBrightness()))!.First();
        if (worn.Classic) { static byte Soft(byte c) => (byte)(100 + c * .60); return new SolidColorBrush(Color.FromRgb(Soft(color.R), Soft(color.G), Soft(color.B))); }
        // Pushed to full strength like paint, and only lightened as far as reading on black needs.
        double top = Math.Max(1.0, Math.Max(color.R, Math.Max(color.G, color.B))); byte Strong(byte c) => (byte)Math.Clamp(255 - (255 - c * 255 / top) * 1.2, 0, 255); var full = Color.FromRgb(Strong(color.R), Strong(color.G), Strong(color.B));
        while (.3 * full.R + .59 * full.G + .11 * full.B < 105) full = Ease.Mix(full, Colors.White, .08); return new SolidColorBrush(full);
    }
    void SaveSettings()
    {
        saveTimer.Stop();
        if (!desktop) return;
        try
        {
            prefs.Design = 3; Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath + ".tmp", JsonSerializer.Serialize(prefs, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(SettingsPath + ".tmp", SettingsPath, true);
        }
        catch (IOException) { if (saveNotice != null) saveNotice.Text = "Settings could not be saved"; }
        catch (UnauthorizedAccessException) { if (saveNotice != null) saveNotice.Text = "Settings folder is read-only"; }
    }
    void Apply(bool rebuild = false)
    {
        if (worn.Name != prefs.Theme) Wear();
        Topmost = prefs.Above;
        var fill = new SolidColorBrush(PanelColour) { Opacity = prefs.Opacity / 100 }; Panel.Background = fill;
        Shadow.Opacity = fill.Opacity; Tint.Opacity = fill.Opacity * (.62 - .4 * coverLight);
        if (rebuild && desktop) { SyncScreens(); SyncWalls(); }
        RefreshBackdrops();
        if (desktop) { saveTimer.Stop(); saveTimer.Start(); }
        Draw();
        sample?.InvalidateVisual();
    }
    // Making or closing a window on every display at once would freeze the picture, so a switch does one window per step.
    int steps = int.MaxValue; bool unfinished;
    bool Step() { if (steps > 0) { steps--; return true; } unfinished = true; return false; }
    /// <summary>Applies a change of wallpaper or overlay a window at a time.</summary>
    void Gently(int after = 0)
    {
        void Go()
        {
            if (exiting) return;
            bool failed = wallFailed; steps = 1; unfinished = false; Calm(); Apply(true); steps = 0;
            if (unfinished) After(45, Go); else { steps = int.MaxValue; if (failed != wallFailed) RefreshStudio(); }
        }
        if (after == 0) Go(); else After(after, Go);
    }
    static void After(int ms, Action run)
    {
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; wait.Tick += (_, _) => { wait.Stop(); run(); }; wait.Start();
    }
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    void ReadSettings()
    {
        try
        {
            var cfg = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(SettingsPath)); if (cfg != null) Migrate(cfg);
            if (cfg is { Size: >= 16 and <= 76, Width: >= 20 and <= 100, X: >= 0 and <= 100, Y: >= 0 and <= 100, Opacity: >= 0 and <= 100, Align: >= 0 and <= 2, Backdrop: >= 0 and <= 3, Smoothness: >= 0 and <= 2, IdleMinutes: >= 1 and <= 60, Picture: not null } && Styles.Contains(cfg.Style) && cfg.Pinned != null && cfg.Disabled != null && !string.IsNullOrWhiteSpace(cfg.Font))
            {
                Brush(cfg.Text); Brush(cfg.Accent); Brush(cfg.Secondary); Brush(cfg.Fill);
                prefs = cfg;
            }
        }
        catch (Exception) { prefs = new(); }
    }
    bool exiting;
    static System.Drawing.Icon AppIcon()
    {
        try { return System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application; }
        catch (Exception) { return System.Drawing.SystemIcons.Application; }
    }
    void StartDesktop()
    {
        ReadSettings();
        desktop = true; shift = prefs.Remember ? prefs.Offset : 0;
        saveTimer.Tick += (_, _) => SaveSettings();
        timer.Tick += (_, _) => { Tune(); WatchWindow(); WatchWalls(); WatchCurtain(); Compose(); Pace(); };
        tray = new Forms.NotifyIcon { Icon = AppIcon(), Text = "Luma Lyrics", Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right) TogglePanel(); };
        ListenForKeys();
        tray.BalloonTipClicked += (_, _) => OpenLuma();
        Closing += (_, e) => { if (leaving) return; e.Cancel = true; fromGallery = false; Tuck(); };
        Application.Current.SessionEnding += (_, _) => leaving = true;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged; Microsoft.Win32.SystemEvents.SessionSwitch += SessionChanged; System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += NetworkChanged;
        Loaded += (_, _) => Apply(true);
        Closed += (_, _) =>
        {
            keys?.Dispose(); keys = null; Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged; Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged; System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= NetworkChanged;
            timer.Stop(); if (drawing) CompositionTarget.Rendering -= Frame; pending?.Cancel(); SaveSettings(); exiting = true; panel?.Close(); studio?.Close();
            tray.Visible = false; tray.Dispose();
            DropSheet(); foreach (var m in mirrors.Values.Concat(walls.Values).Concat(curtain)) m.Close();
            if (walls.Count > 0) RepaintDesktop();
            if (held) SetThreadExecutionState(0x80000000);
        };
    }
    bool Moving => playing || clock.IsRunning;
    bool ShellShown => studio is { IsVisible: true } && studio.WindowState != WindowState.Minimized;
    bool SampleMoves => ShellShown && !buried && (hovered != null || Moving && sample?.IsVisible == true);
    bool LyricsMove => cues.Length > 0 && prefs.Show && Moving && (StageView.IsVisible && WindowState != WindowState.Minimized || Stages.Any());
    /// <summary>Follow the display's refresh while something moves, and release it when nothing does.</summary>
    void Pace()
    {
        bool wanted = !locked && (SampleMoves || LyricsMove);
        if (wanted == drawing) return;
        drawing = wanted;
        if (wanted) CompositionTarget.Rendering += Frame; else CompositionTarget.Rendering -= Frame;
    }
    void Frame(object? sender, EventArgs e)
    {
        // WPF can raise this more than once for the same frame.
        var at = ((RenderingEventArgs)e).RenderingTime; if (at == lastFrame || !Due(at)) return;
        if (SampleMoves)
        {
            if (SheetParts.FirstOrDefault(x => x.Words.Sample) is { } stage) stage.Words.Redraw();
            if (sample is { IsVisible: true, Host: not null }) sample.Redraw(); hovered?.Redraw();
        }
        if (!LyricsMove) return;
        if (StageView.IsVisible && WindowState != WindowState.Minimized)
        {
            StageView.Redraw();
            if (duration > 0) Progress.Width = Math.Clamp(LiveTime() / duration, 0, 1) * Rail.ActualWidth;
        }
        foreach (var view in Stages) view.Redraw();
        // Refreshes come less evenly while the picture rests. That is no sign of a slow PC.
        if (LyricView.Drawn == drawnBefore) Calm(); drawnBefore = LyricView.Drawn;
    }
    int drawnBefore;
    int DesktopTest()
    {
        SettingsPath = Path.Combine(Path.GetTempPath(), "luma-test-" + Guid.NewGuid() + ".json");
        try
        {
            StartDesktop(); Show(); timer.Stop();
            PreviewSong(this, new RoutedEventArgs());
            prefs.Overlay = true; prefs.Remember = true; prefs.Offset = 1.3; prefs.Style = "Embers"; prefs.Y = 52;
            Apply(true); UpdateLayout();
            if (mirrors.Count != Forms.Screen.AllScreens.Length || mirrors.Values.Any(m => !m.IsVisible)) return 10;
            foreach (var m in mirrors.Values)
            {
                m.UpdateLayout();
                var handle = new WindowInteropHelper(m).Handle;
                if ((GetWindowLong(handle, -20) & 0x20) == 0 || m.ActualWidth <= 10) return 11;
                var bounds = Forms.Screen.FromHandle(handle);
                if (mirrors[bounds.DeviceName] != m) return 12;
            }
            prefs.Show = false; Apply();
            if (mirrors.Values.Any(m => m.IsVisible)) return 13;
            prefs.Disabled.Add(Forms.Screen.AllScreens[0].DeviceName); Apply(true);
            if (mirrors.Count != Forms.Screen.AllScreens.Length - 1) return 14;
            SaveSettings(); prefs = new(); ReadSettings();
            if (prefs.Offset != 1.3 || prefs.Show || prefs.Style != "Embers" || prefs.Disabled.Count != 1) return 15;
            Reset(); if (shift != 1.3) return 16;
            Options(this, new RoutedEventArgs()); studio!.UpdateLayout();
            for (int i = 0; i < tabs.Length; i++) { Go(i); studio.UpdateLayout(); if (tab != i || (scroll!.IsVisible ? page!.Children.Count < 2 : !nowPage.IsVisible)) return 17; }
            prefs.Overlay = prefs.Wallpaper = true; prefs.Disabled.Clear(); prefs.Backdrop = 3; prefs.Fill = "#204060"; prefs.Online = false; Apply(true);
            if (((SolidColorBrush)Backdrop().Brush).Color != Color.FromRgb(0x20, 0x40, 0x60)) return 19;
            ResetDesktop(); if (walls.Count + mirrors.Count + curtain.Count != 0) return 20;
            prefs = new(); if (!prefs.Online) return 21;
            ReadSettings(); if (prefs.Wallpaper || prefs.Overlay || prefs.Online || prefs.Backdrop != 3 || prefs.Fill != "#204060") return 22;
            returnToPlayer = true; studio.Close(); if (!IsVisible || studio != null) return 18;
            prefs.TrayTold = true; Close(); if (IsVisible || exiting) return 23;
            OpenLuma(); if (!IsVisible) return 24;
            Options(this, new RoutedEventArgs()); studio!.Close(); if (IsVisible || studio != null || exiting) return 25;
            OpenLuma(); if (studio == null) return 26;
            TogglePanel(); if (panel is not { IsVisible: true }) return 27; panel.UpdateLayout(); panel?.Close(); if (panel != null) return 27;
            File.WriteAllText(SettingsPath, "{\"Style\":\"Messages\",\"Size\":76,\"Align\":0,\"Auto\":true,\"Wallpaper\":true,\"Font\":\"Segoe UI\",\"Pinned\":[\"Classic\",\"Constellation\"]}"); prefs = new(); ReadSettings();
            if (prefs.Style != "Thread" || prefs.Size != 76 || !prefs.Wallpaper || prefs.Font != "Auto" || !prefs.Pinned.SetEquals(["Lines", "Constellation"])) return 28;
            return 0;
        }
        finally { Leave(); File.Delete(SettingsPath); }
    }
    void RestorePlayer() { if (studio != null) { if (studio.WindowState == WindowState.Minimized) studio.WindowState = WindowState.Normal; studio.Activate(); return; } Show(); WindowState = WindowState.Normal; Activate(); }
    /// <summary>Takes everything of Luma's off the desktop, and keeps it off until it is turned on again.</summary>
    void ResetDesktop()
    {
        prefs.Wallpaper = prefs.Overlay = false;
        DropCurtain(false); Apply(true); RefreshStudio(); RepaintDesktop(); SaveSettings();
    }
    bool leaving, fromGallery;
    /// <summary>Closing a window leaves Luma running in the notification area. Only Exit, an update or Windows shutting down ends it.</summary>
    void Tuck()
    {
        Hide(); Pace();
        if (prefs.TrayTold) return;
        prefs.TrayTold = true; saveTimer.Stop(); saveTimer.Start();
        tray?.ShowBalloonTip(6000, "Luma is still running", "Click its icon by the clock to open it or to exit.", Forms.ToolTipIcon.None);
    }
    void Leave() { leaving = true; Close(); }
    /// <summary>Brings back whichever window was closed last.</summary>
    void OpenLuma() { if (studio == null && !IsVisible && fromGallery) Options(this, new RoutedEventArgs()); else RestorePlayer(); }
    // Nothing can be seen while Windows is locked, so nothing is drawn.
    void SessionChanged(object sender, Microsoft.Win32.SessionSwitchEventArgs e) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock or Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect) locked = true;
        else if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock or Microsoft.Win32.SessionSwitchReason.ConsoleConnect) locked = false;
        Pace();
    }));
    void DisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(() => { wallsAt = ""; SyncScreens(); SyncWalls(); RefreshStudio(); }));
    void SyncScreens()
    {
        var screens = Forms.Screen.AllScreens.Where(x => prefs.Overlay && !prefs.Disabled.Contains(x.DeviceName)).ToArray();
        foreach (var key in mirrors.Keys.ToArray()) if (!screens.Any(x => x.DeviceName == key) && Step()) { mirrors[key].Close(); mirrors.Remove(key); }
        foreach (var screen in screens)
        {
            if (!mirrors.TryGetValue(screen.DeviceName, out var m))
            {
                if (!Step()) continue;
                var view = new LyricView { Host = this, Overlay = true, ClipToBounds = true };
                m = new Window
                {
                    Content = view,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    Topmost = true,
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ResizeMode = ResizeMode.NoResize,
                    Width = 10,
                    Height = 10
                };
                mirrors.Add(screen.DeviceName, m);
                var handle = new WindowInteropHelper(m).EnsureHandle();
                SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x20 | 0x08000000 | 0x80);
            }
            var bounds = screen.WorkingArea;
            int width = (int)(bounds.Width * prefs.Width / 100), height = Math.Min(bounds.Height, (int)(bounds.Height * .30));
            // Twice, because arriving on a display with other scaling makes Windows resize the window.
            for (int pass = 0; pass < 2; pass++) SetWindowPos(new WindowInteropHelper(m).Handle, new IntPtr(-1), bounds.X + (int)((bounds.Width - width) * prefs.X / 100),
                bounds.Y + (int)((bounds.Height - height) * prefs.Y / 100), width, height, 0x10);
        }
    }
    void UpdateViews(bool lyrics)
    {
        StageView.Host = this;
        bool visible = lyrics && prefs.Show && (!prefs.HidePaused || playing || clock.IsRunning || !desktop);
        ((FrameworkElement)Previous.Parent).Visibility = lyrics ? Visibility.Collapsed : Visibility.Visible;
        StageView.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Stage.MinHeight = mini ? Math.Clamp(prefs.Size * 1.55, 44, 92) : lyrics ? Math.Max(166, prefs.Size * 4.1) : 166;
        if (lyrics && !visible)
        {
            ((FrameworkElement)Previous.Parent).Visibility = Visibility.Visible;
            Previous.Visibility = Next.Visibility = Visibility.Collapsed;
            Line.Text = prefs.Show ? "Playback paused" : "Lyrics hidden";
        }
        // While frames are being drawn anyway, one more in between would only be one window more to hand over.
        if (visible && !drawing) StageView.InvalidateVisual();
        if (sample?.IsVisible == true && !drawing) sample.InvalidateVisual();
        if (!desktop) return;
        bool needsPosition = false;
        foreach (var m in mirrors.Values)
        {
            if (visible && !m.IsVisible && Step()) { m.Show(); needsPosition = true; }
            if (!visible && m.IsVisible) { m.Hide(); needsPosition = true; }
            if (visible && m.IsVisible && !drawing) ((LyricView)m.Content).InvalidateVisual();
        }
        if (needsPosition) SyncScreens();
        wallWords = visible; foreach (var x in walls.Values.Concat(curtain.TakeLast(1)).Select(x => x.Content).OfType<Vista>()) x.Lyrics.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
        foreach (var x in SheetParts) x.Words.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
        if (!drawing) foreach (var view in Stages) view.InvalidateVisual();
        bool keep = (prefs.Awake || curtain.Count > 0) && visible && (playing || clock.IsRunning);
        if (keep != held) { SetThreadExecutionState(keep ? 0x80000002u : 0x80000000u); held = keep; }
    }
}
