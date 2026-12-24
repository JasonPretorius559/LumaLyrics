using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Luma;

/// <summary>Lyrics behind the desktop icons, and a full-screen view that hands over to the Windows lock screen.</summary>
public partial class Player
{
    /// <summary>A picture that crossfades when it changes, with lyrics on top.</summary>
    sealed class Vista : Grid
    {
        readonly Border back = new(), front = new(), shade = new() { Background = Brushes.Black, Opacity = 0 };
        readonly BitmapCache cache = new(); readonly Grid scene;
        protected override void OnDpiChanged(DpiScale old, DpiScale now) { base.OnDpiChanged(old, now); cache.RenderAtScale = now.DpiScaleX; }
        public readonly LyricView Lyrics = new() { Wall = true, VerticalAlignment = VerticalAlignment.Center };
        public Vista()
        {
            Background = Brushes.Black; ClipToBounds = true;
            // The scene stands still behind the lyrics, so it is kept as one finished picture instead of being blended again every frame.
            scene = new Grid { ClipToBounds = true }; foreach (var x in new[] { back, front, shade }) scene.Children.Add(x);
            pattern.Visibility = Visibility.Collapsed; scene.Children.Add(pattern);
            Children.Add(scene); Children.Add(Lyrics);
            Loaded += (_, _) => cache.RenderAtScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        }
        readonly System.Windows.Shapes.Path pattern = new() { IsHitTestVisible = false }; string marked = "";
        /// <summary>The pattern of the theme lies on its own scene. On covers and pictures there is none.</summary>
        public void Mark(string kind, int figure, string colour, bool light)
        {
            string now = kind + figure + colour; if (now == marked) return; marked = now; Patterns.Lay(pattern, kind, figure, colour, light); if (back.Background == null) Keep();
        }
        bool dimmed;
        /// <summary>A plain scene is one picture already and needs no second copy in memory.</summary>
        void Keep() => scene.CacheMode = dimmed || pattern.Visibility == Visibility.Visible ? cache : null;
        public void Show(Brush brush, double dim)
        {
            if (front.Background == brush) return;
            back.Background = front.Background; front.Background = brush;
            // Keeping the picture finished while it changes would mean finishing it again on every frame, on every display.
            scene.CacheMode = null;
            front.To(OpacityProperty, 1, back.Background == null ? 0 : .7, 0, null, () => { if (front.Background != brush) return; back.Background = null; Keep(); }); dimmed = dim > 0; shade.To(OpacityProperty, dim, .65);
        }
    }

    readonly Dictionary<string, Window> walls = new();
    readonly List<Window> curtain = new();
    Brush? coverScene; (string Path, Brush? Brush) picture;
    TextBlock? clockFace, clockDate, nowTitle, nowArtist; Border? nowCover;
    IEnumerable<Vista> Sceneries => walls.Values.Concat(curtain).Select(x => x.Content).OfType<Vista>();
    IEnumerable<LyricView> Stages => mirrors.Values.Where(x => x.IsVisible).Select(x => (LyricView)x.Content)
        .Concat(walls.Where(x => !covered.Contains(x.Key)).Select(x => x.Value).Concat(curtain).Select(x => ((Vista)x.Content).Lyrics).Where(x => x.IsVisible))
        .Where(x => x.Host != null).Concat(SheetParts.Where(x => !x.Words.Sample && x.Words.IsVisible && !(x.Words.Wall && walls.Count <= covered.Count)).Select(x => x.Words));

    // ---- backdrops ---------------------------------------------------------------------------------------------
    (Brush Brush, double Dim) Backdrop()
    {
        if (prefs.Backdrop == 1 && coverScene != null) return (coverScene, worn.Classic ? .36 + .3 * coverLight : .5 + .26 * coverLight);
        if (prefs.Backdrop == 2 && prefs.Picture != "")
        {
            if (picture.Path != prefs.Picture)
            {
                picture = (prefs.Picture, null);
                try
                {
                    var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 2560; image.UriSource = new Uri(prefs.Picture); image.EndInit(); image.Freeze();
                    var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill }; brush.Freeze(); picture.Brush = brush;
                }
                catch (Exception) { /* A moved or unreadable picture falls back to the look's colours. */ }
            }
            if (picture.Brush != null) return (picture.Brush, .38);
        }
        if (prefs.Backdrop == 3) return (Brush(prefs.Fill), 0);
        return (Sky(activeIndex), 0);
    }
    void RefreshBackdrops()
    {
        Tint.Background = coverScene; Tint.Opacity = prefs.Opacity / 100 * (.62 - .4 * coverLight);
        // Now Playing always takes the album's colours in Classic, and the theme's in every other.
        if (tab == 0) scene2?.Show(StageCover ? coverScene! : Sky(activeIndex), !StageCover ? 0 : worn.Classic ? .24 + .42 * coverLight : .5 + .26 * coverLight); if (scene2 != null) Lay(scene2, scene2.Lyrics);
        TrimStage();
        if (walls.Count + curtain.Count == 0) return;
        var (brush, dim) = Backdrop(); foreach (var s in Sceneries) { s.Show(brush, dim); Lay(s, s.Lyrics); }
        void Lay(Vista s, LyricView v) => s.Mark(Bare(prefs.Style) || !OnSky(v) ? "" : LookOf(prefs.Style).Pattern, activeIndex, LookOf(prefs.Style).Lit, worn.Light);
    }
    /// <summary>How bright the cover is, 0 to 1. Pale covers are dimmed more, so white type stays readable.</summary>
    double coverLight;
    static double Brightness(BitmapSource cover)
    {
        var small = new FormatConvertedBitmap(cover, PixelFormats.Gray8, null, 0); var buf = new byte[small.PixelWidth * small.PixelHeight]; small.CopyPixels(buf, small.PixelWidth, 0);
        return buf.Average(x => (double)x) / 255;
    }
    static Brush Diffuse(BitmapSource cover)
    {
        var v = new DrawingVisual { Effect = new BlurEffect { Radius = 70 } };
        using (var dc = v.RenderOpen()) dc.DrawImage(cover, new Rect(-90, -230, 820, 820));
        var b = new RenderTargetBitmap(640, 360, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze();
        var brush = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; brush.Freeze(); return brush;
    }

    // ---- wallpaper ---------------------------------------------------------------------------------------------
    delegate bool EnumProc(IntPtr hwnd, IntPtr state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string? title);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc visit, IntPtr state);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr w, IntPtr l, uint flags, uint wait, out IntPtr result);
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, ref System.Drawing.Point p, int count);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }
    readonly HashSet<string> covered = new(), hidden = new(); DateTime looked;
    /// <summary>Whether a window hides the wallpaper on its display: maximized or full screen, solid, and on this virtual desktop.</summary>
    static bool Covers(IntPtr h)
    {
        if (!IsWindowVisible(h) || IsIconic(h) || DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return false;
        if ((GetWindowLong(h, -20) & 0x20) != 0) return false; // click-through layers, such as our own overlay
        if (!IsZoomed(h))
        {
            var screen = Forms.Screen.FromHandle(h).Bounds;
            if (!GetWindowRect(h, out var r) || r.Left > screen.Left || r.Top > screen.Top || r.Right < screen.Right || r.Bottom < screen.Bottom || (GetWindowLong(h, -20) & 0x80000) != 0) return false;
        }
        var name = new System.Text.StringBuilder(64); GetClassName(h, name, 64);
        return name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow");
    }

    /// <summary>Asks Explorer for the layer between the wallpaper and the icons. Newer builds of Windows 11 keep it inside Progman.</summary>
    static (IntPtr Parent, IntPtr Icons) DesktopLayer()
    {
        var progman = FindWindow("Progman", null); if (progman == IntPtr.Zero) return default;
        SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out _);
        var icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (icons != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "WorkerW", null) != IntPtr.Zero) return (progman, icons);
        IntPtr layer = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) layer = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
            return layer == IntPtr.Zero;
        }, IntPtr.Zero);
        return (layer, IntPtr.Zero);
    }
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hwnd, IntPtr area, IntPtr region, uint flags);
    /// <summary>Has Explorer draw the user's own wallpaper again, so no last frame of ours stays behind. No Windows setting is touched.</summary>
    static void RepaintDesktop()
    {
        const uint all = 0x1 | 0x4 | 0x80; // invalidate, erase, children too
        var (layer, _) = DesktopLayer(); if (layer != IntPtr.Zero) RedrawWindow(layer, IntPtr.Zero, IntPtr.Zero, all);
        var progman = FindWindow("Progman", null); if (progman != IntPtr.Zero && progman != layer) RedrawWindow(progman, IntPtr.Zero, IntPtr.Zero, all);
    }
    bool wallFailed; string wallsAt = "";
    void SyncWalls()
    {
        var screens = Forms.Screen.AllScreens.Where(x => prefs.Wallpaper && !prefs.Disabled.Contains(x.DeviceName)).ToArray();
        foreach (var key in walls.Keys.ToArray())
            if (!screens.Any(x => x.DeviceName == key) || !IsWindow(new WindowInteropHelper(walls[key]).Handle)) { if (!Step()) continue; DropSheet(); walls[key].Close(); walls.Remove(key); wallsAt = ""; }
        if (screens.Length == 0) return;
        // Asking Explorer for its layer and placing the windows takes a while, and is only needed when the displays changed.
        string places = string.Join("|", screens.Select(x => x.DeviceName + x.Bounds)); if (places == wallsAt && screens.All(x => walls.ContainsKey(x.DeviceName))) { RefreshBackdrops(); return; }
        var (parent, icons) = DesktopLayer(); wallFailed = parent == IntPtr.Zero; if (wallFailed) return;
        foreach (var screen in screens)
        {
            if (!walls.TryGetValue(screen.DeviceName, out var wall))
            {
                if (!Step()) continue;
                wall = new Window { Content = WallScene(), WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = Brushes.Black, Width = 10, Height = 10, Left = -20000, Top = -20000, Title = "Luma wallpaper" };
                walls.Add(screen.DeviceName, wall);
                var made = new WindowInteropHelper(wall).EnsureHandle();
                SetWindowLong(made, -16, GetWindowLong(made, -16) & ~unchecked((int)0x80C40000) | 0x40000000);
                SetWindowLong(made, -20, GetWindowLong(made, -20) | 0x08000000 | 0x20);
                SetParent(made, parent); wall.Show();
            }
            var at = new System.Drawing.Point(screen.Bounds.X, screen.Bounds.Y); MapWindowPoints(IntPtr.Zero, parent, ref at, 1);
            for (int pass = 0; pass < 2; pass++) SetWindowPos(new WindowInteropHelper(wall).Handle, icons, at.X, at.Y, screen.Bounds.Width, screen.Bounds.Height, 0x10);
        }
        if (screens.All(x => walls.ContainsKey(x.DeviceName))) wallsAt = places;
        RefreshBackdrops();
    }
    Vista WallScene()
    {
        var scene = new Vista(); scene.Lyrics.Host = this; scene.Lyrics.Visibility = wallWords ? Visibility.Visible : Visibility.Hidden;
        scene.SizeChanged += (_, _) => scene.Lyrics.Height = scene.ActualHeight * .5; return scene;
    }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point at);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint which);
    bool buried; DateTime dug;
    /// <summary>Runs with the slow timer: Luma's own window rests while other windows lie over all of it.</summary>
    void WatchWindow()
    {
        if (!ShellShown || curtain.Count > 0) { buried = curtain.Count > 0; return; }
        if ((DateTime.UtcNow - dug).TotalMilliseconds < 200) return; dug = DateTime.UtcNow;
        var handle = new WindowInteropHelper(studio!).Handle; if (!GetWindowRect(handle, out var r)) { buried = false; return; }
        bool seen = false;
        for (int x = 0; x < 9 && !seen; x++) for (int y = 0; y < 7 && !seen; y++)
            seen = GetAncestor(WindowFromPoint(new(r.Left + 12 + (r.Right - r.Left - 24) * x / 8, r.Top + 12 + (r.Bottom - r.Top - 24) * y / 6)), 2) == handle;
        buried = !seen;
    }
    /// <summary>Runs with the slow timer: recovers from an Explorer restart and rests while a maximized window hides the wallpaper.</summary>
    void WatchWalls()
    {
        covered.Clear();
        if (walls.Count == 0) return;
        // The lock view lies over everything.
        if (curtain.Count > 0) { covered.UnionWith(walls.Keys); return; }
        if (walls.Values.Any(x => !IsWindow(new WindowInteropHelper(x).Handle)) || wallsAt == "" && !unfinished) { SyncWalls(); return; }
        if ((DateTime.UtcNow - looked).TotalMilliseconds > 400)
        {
            looked = DateTime.UtcNow; hidden.Clear();
            EnumWindows((h, _) => { if (Covers(h)) hidden.Add(Forms.Screen.FromHandle(h).DeviceName); return true; }, IntPtr.Zero);
        }
        covered.UnionWith(hidden);
    }

    // ---- Spotify's window --------------------------------------------------------------------------------------
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int size);
    IntPtr spotify; DateTime soughtSpotify; string spotifyTitle = "";
    readonly System.Text.StringBuilder caption = new(512);
    /// <summary>
    /// Windows can take ten seconds to pass on that Spotify was paused, but Spotify's own window drops the song name at once.
    /// Null means the window can't tell, for instance while it is closed to the notification area.
    /// </summary>
    bool? SpotifyPaused()
    {
        if (watched?.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase) != true) return null;
        if (!IsWindow(spotify) && (DateTime.UtcNow - soughtSpotify).TotalSeconds > 5)
        {
            // Going through every program can take half a second, so it happens away from the drawing.
            soughtSpotify = DateTime.UtcNow; spotify = IntPtr.Zero;
            System.Threading.Tasks.Task.Run(() =>
            {
                var found = IntPtr.Zero; try { foreach (var p in System.Diagnostics.Process.GetProcessesByName("Spotify")) using (p) if (p.MainWindowTitle != "") found = p.MainWindowHandle; } catch (Exception) { /* It closed while being looked at. */ }
                if (found != IntPtr.Zero) Dispatcher.BeginInvoke(() => spotify = found);
            });
        }
        caption.Clear(); if (spotify == IntPtr.Zero || GetWindowText(spotify, caption, 512) == 0) { spotifyTitle = ""; return null; }
        spotifyTitle = caption.ToString();
        return spotifyTitle is "Spotify" or "Spotify Free" or "Spotify Premium" ? true : spotifyTitle.Contains(" - ") ? false : null;
    }

    // ---- lyric lock screen -------------------------------------------------------------------------------------
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
    static uint InputTime() { var x = new LastInput { Size = 8 }; GetLastInputInfo(ref x); return x.Time; }
    uint curtainInput; DateTime curtainShown, curtainStill; bool lifting, idleSpent, curtainReady;
    void ShowCurtain()
    {
        if (curtain.Count > 0) return;
        lifting = curtainReady = false; curtainShown = curtainStill = DateTime.UtcNow; curtainInput = InputTime();
        foreach (var screen in Forms.Screen.AllScreens.OrderBy(x => x.Primary))
        {
            var scene = new Vista(); scene.Lyrics.Host = this;
            scene.SizeChanged += (_, _) => { scene.Lyrics.Height = scene.ActualHeight * .44; scene.Lyrics.Margin = new Thickness(0, scene.ActualHeight * .1, 0, 0); };
            if (screen.Primary) Furnish(scene); else scene.Lyrics.Visibility = Visibility.Collapsed;
            var w = new Window { Content = scene, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = screen.Primary, Background = Brushes.Black, Cursor = Cursors.None, Width = 10, Height = 10, Title = "Luma lock screen", FontFamily = Shape.Sans, Foreground = Brushes.White };
            curtain.Add(w);
            SetWindowPos(new WindowInteropHelper(w).EnsureHandle(), new IntPtr(-1), screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height, 0x10);
            w.Show();
            SetWindowPos(new WindowInteropHelper(w).Handle, new IntPtr(-1), screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height, 0x10);
            scene.To(OpacityProperty, 1, .7, 0);
        }
        RefreshBackdrops(); Draw(); WatchCurtain(); Pace();
    }
    void Furnish(Vista scene)
    {
        var top = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 72, 0, 0) };
        clockDate = Label("", 22, "#DD" + SceneInk(false)[1..], true); clockDate.HorizontalAlignment = HorizontalAlignment.Center;
        clockFace = Headline("", 124 / (worn.Classic || worn.Face == "Inter" ? 1 : 1.35), SceneInk(false)); clockFace.HorizontalAlignment = HorizontalAlignment.Center; clockFace.Margin = new Thickness(0, -14, 0, 0);
        top.Children.Add(clockDate); top.Children.Add(clockFace); scene.Children.Add(top);
        var now = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 56) };
        nowCover = new Border { Width = 54, Height = 54, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 15, 0) };
        nowTitle = Label("", 18, SceneInk(false), true); nowTitle.MaxWidth = 460; nowTitle.TextWrapping = TextWrapping.NoWrap; nowTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        nowArtist = Label("", 15, "#B8" + SceneInk(false)[1..]); nowArtist.MaxWidth = 460; nowArtist.TextWrapping = TextWrapping.NoWrap; nowArtist.TextTrimming = TextTrimming.CharacterEllipsis;
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; names.Children.Add(nowTitle); names.Children.Add(nowArtist);
        now.Children.Add(nowCover); now.Children.Add(names); scene.Children.Add(now);
    }
    /// <summary>Runs with the slow timer. Windows reports input even when another app holds the keyboard, so any key or movement ends the view.</summary>
    void WatchCurtain()
    {
        uint input = InputTime();
        if (curtain.Count == 0)
        {
            uint idle = unchecked((uint)Environment.TickCount - input);
            if (idle < 2000) idleSpent = false;
            if (prefs.IdleStart && !idleSpent && playing && cues.Length > 0 && idle > prefs.IdleMinutes * 60000) { idleSpent = true; ShowCurtain(); }
            return;
        }
        clockFace!.Text = DateTime.Now.ToString("t"); clockDate!.Text = DateTime.Now.ToString("dddd, d MMMM");
        nowTitle!.Text = title; nowArtist!.Text = artist; nowCover!.Background = Cover.Background; nowCover.Visibility = Cover.Background == null ? Visibility.Collapsed : Visibility.Visible;
        // The hand that opened the view is often still on the mouse. Wait for a still second, though never longer than five.
        if (!curtainReady)
        {
            if (input != curtainInput) { curtainInput = input; curtainStill = DateTime.UtcNow; }
            curtainReady = (DateTime.UtcNow - curtainStill).TotalSeconds > 1 || (DateTime.UtcNow - curtainShown).TotalSeconds > 5;
        }
        else if (input != curtainInput) LiftCurtain();
    }
    // Windows keeps Win+L for itself, so the lyric lock screen has the nearest shortcut an app may use.
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanEx(char c, IntPtr layout);
    HwndSource? keys; bool keyHeld;
    /// <summary>On a few keyboards, Polish for one, Ctrl+Alt+L is how a letter is typed. It is left alone there.</summary>
    static bool TypesWithIt() => System.Windows.Forms.InputLanguage.InstalledInputLanguages.Cast<System.Windows.Forms.InputLanguage>().Any(x => "łŁ".Any(c => VkKeyScanEx(c, x.Handle) is var k && k != -1 && (k & 0xFF) == 0x4C && (k >> 8 & 6) == 6));
    void ListenForKeys()
    {
        if (keys == null)
        {
            keys = new HwndSource(new HwndSourceParameters("Luma keys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            keys.AddHook((IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (message == 0x312) { handled = true; if (curtain.Count == 0 && !locked) { panel?.Close(); ShowCurtain(); } }
                return IntPtr.Zero;
            });
        }
        if (keyHeld) UnregisterHotKey(keys.Handle, 1);
        keyHeld = prefs.LockKey && !TypesWithIt() && RegisterHotKey(keys.Handle, 1, 0x4003, 0x4C); // Ctrl+Alt+L, once per press
    }
    void LiftCurtain()
    {
        if (lifting) return; lifting = true;
        // Lock first and uncover afterwards, so the desktop is not shown in between.
        bool locked = prefs.LockAfter && LockWorkStation();
        var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(locked ? 1.5 : .05) };
        wait.Tick += (_, _) => { wait.Stop(); DropCurtain(!locked); }; wait.Start();
    }
    void DropCurtain(bool fade)
    {
        var old = curtain.ToArray(); curtain.Clear();
        foreach (var w in old) { if (fade) { ((UIElement)w.Content).To(OpacityProperty, 0, .25, null, null, w.Close); } else w.Close(); }
    }
}
