using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shell;
using System.Collections.Generic;
namespace Luma;

public partial class Player
{
    static readonly string[] Captions ={
        "Lines glide up the screen and fill with colour as they are sung.",
        "One big line, swept from left to right in time with the voice.",
        "Words come into focus where they stand, like a lens finding them.",
        "A chat thread. Bubbles grow as the words are typed in.",
        "Short phrases spring through the centre with a symbol above.",
        "A tight stack of words, bulging through a real lens.",
        "Fisheye, with a symbol beside every word that has one.",
        "The lyric typed out as code under a blinking red cursor.",
        "Codestyle, with a symbol for the words that have one.",
        "One word at a time, landing hard in heavy capitals.",
        "Flashbang, with a symbol above the words that have one.",
        "A strip of words sliding sideways through the lens.",
        "Three reels. Each word drops in and rolls the last one out.",
        "The verse climbs through the centre so you can read ahead.",
        "A rising wall of type. Each word pops in letter by letter.",
        "A line draws itself, and every word lights a node on it.",
        "Each line traced star by star.",
        "Every word spins another strand of the web.",
        "A slow record whose dots snap into the words. Move your pointer through it.",
        "A swaying rose. Its petals snap into the words and part around your pointer."
    };
    static readonly string[][] Skies = [
        ["200B32","541356","CA306C","FF985F"],
        ["07142A","113D63","227A9C","E3B88A"],
        ["051E26","0E5554","28A383","DAE880"],
        ["210E26","6D2641","D5574A","FFBB7C"],
        ["070D20","1C2048","634895","DDA3CF"],
        ["120922","5E145D","D32F68","FF9A56"]
    ];
    readonly Dictionary<int, ImageBrush> smallSkies = new();
    // Two large backdrops are enough for a crossfade. Repainting them keeps graphics memory level however many styles are tried.
    readonly (int Sky, WriteableBitmap? Bitmap, ImageBrush? Brush)[] largeSkies = [(-1, null, null), (-1, null, null)];
    int newestSky;
    ImageBrush Sky(int index, bool small = false)
    {
        int n = index % Skies.Length;
        if (small) { if (smallSkies.TryGetValue(n, out var cached)) return cached; }
        else
        {
            int held = Array.FindIndex(largeSkies, x => x.Sky == n);
            if (held >= 0) { newestSky = held; return largeSkies[held].Brush!; }
        }
        int w = small ? 360 : 1440, h = small ? 215 : 690;
        var stops = Skies[n].Select(x => System.Convert.ToInt32(x, 16)).ToArray();
        var pixels = new int[w * h];
        System.Threading.Tasks.Parallel.For(0, h, y =>
        {
            uint seed = (uint)(y + 1) * 2654435769; seed = (seed ^ seed >> 15) * 2246822519; seed = (seed ^ seed >> 13) * 3266489917;
            var rnd = new Random((int)((seed ^ seed >> 16) & 0x7FFFFFFF)); // neighbouring seeds would streak the grain
            double v = (double)y / h;
            double lum = small ? .77 : 1 - Math.Pow(Math.Clamp((v - .36) / .63, 0, 1), 1.32);
            for (int x = 0; x < w; x++)
            {
                double u = (double)x / w;
                double band = v - .52 + .13 * u;
                double level = Math.Clamp(.12 + u * .52 + .4 * Math.Exp(-band * band * 8) - .3 * (1 - u) * (1 - u) - .22 * (1 - v), 0, .9999) * 3;
                int a = (int)level;
                double f = level - a, noise = (rnd.NextDouble() - .5) * (small ? 30 : 36);
                int Channel(int shift)
                {
                    var c = ((stops[a] >> shift) & 255) * (1 - f) + ((stops[a + 1] >> shift) & 255) * f;
                    return (int)Math.Clamp((c + noise) * lum, 0, 255);
                }
                pixels[y * w + x] = Channel(16) << 16 | Channel(8) << 8 | Channel(0);
            }
        });
        if (!small)
        {
            newestSky = 1 - newestSky; ref var slot = ref largeSkies[newestSky];
            if (slot.Bitmap == null) { slot.Bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); slot.Brush = new ImageBrush(slot.Bitmap) { Stretch = Stretch.Fill }; }
            slot.Bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0); slot.Sky = n;
            return slot.Brush!;
        }
        var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
        bitmap.Freeze(); var brush = new ImageBrush(bitmap) { Stretch = Stretch.Fill }; brush.Freeze();
        smallSkies[n] = brush; return brush;
    }
    Border pop = null!, hero = null!;
    Grid stageArea = null!;
    Headline headline = null!; Border backdrop = null!, mark = null!; TranslateTransform stageShift = null!, markShift = null!, popShift = null!; bool panelOpen; int shownIndex;
    TextBlock category = null!, blurb = null!, sourceInfo = null!;
    Button pinButton = null!, findButton = null!, playerButton = null!;
    UniformGrid cards = null!;
    ScrollViewer gallery = null!;
    StackPanel dots = null!;
    readonly List<Border> tileFrames = [];
    readonly List<Border> badges = [];
    LyricView? hovered;
    bool returnToPlayer;
    string currentHero = "";
    int activeIndex => Math.Max(0, Array.IndexOf(Styles, prefs.Style));
    Button Ghost(string caption, Action action, double size = 14)
    {
        var b = Chip(caption, action);
        b.Background = Brushes.Transparent; b.Foreground = Brushes.White;
        b.FontSize = size; b.FontWeight = FontWeights.Normal; b.Padding = new Thickness(11, 7, 11, 7);
        return b;
    }
    Button SymbolButton(string code, string tip, Action action)
    {
        var b = Ghost(code, action, 15);
        b.FontFamily = new FontFamily("Segoe MDL2 Assets"); b.ToolTip = tip; b.Width = 36; b.Height = 34; b.Padding = new Thickness(0);
        return b;
    }
    Border Glass(UIElement child, double radius = 25) => new()
    {
        Child = child,
        CornerRadius = new CornerRadius(radius),
        Background = Brush("#99100E14"),
        BorderBrush = Brush("#24FFFFFF"),
        BorderThickness = new Thickness(1),
        Padding = new Thickness(3)
    };
    void Pick(int index)
    {
        prefs.Style = Styles[(index + Styles.Length) % Styles.Length];
        Apply(true); UpdateHero(); Rise();
    }
    void Rise() { if (gallery.VerticalOffset > 0) gallery.To(Glide.OffsetProperty, 0, .6, gallery.VerticalOffset); }
    void Tab(int n)
    {
        bool swap = panelOpen && tab != n;
        tab = tab == n ? -1 : n; RefreshStudio(); scroll?.ScrollToTop(); Rise();
        if (swap && page != null) page.To(OpacityProperty, 1, .3, 0);
    }
    /// <summary>The highlight slides between tabs instead of jumping.</summary>
    void MarkTab()
    {
        if (tab < 0 || nav.Length == 0) { mark.To(OpacityProperty, 0, .2); return; }
        var target = nav[tab]; target.UpdateLayout();
        double x = target.TranslatePoint(new Point(), (UIElement)mark.Parent).X; bool hidden = mark.Opacity < .05;
        markShift.To(TranslateTransform.XProperty, x, hidden ? 0 : .42); mark.To(WidthProperty, target.ActualWidth, hidden ? 0 : .42); mark.To(OpacityProperty, 1, .2);
    }
    void ShowPanel(bool open)
    {
        if (open == panelOpen) return;
        panelOpen = open;
        if (open) pop.Visibility = Visibility.Visible;
        var scale = (ScaleTransform)((TransformGroup)pop.RenderTransform).Children[0];
        foreach (var axis in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) scale.To(axis, open ? 1 : .94, open ? .4 : .18, open ? .9 : null, open ? Glide.Pop : null);
        popShift.To(TranslateTransform.YProperty, open ? 0 : -8, open ? .4 : .18, open ? -14 : null);
        pop.To(OpacityProperty, open ? 1 : 0, open ? .22 : .16, open ? 0 : null, null, () => { if (!panelOpen) pop.Visibility = Visibility.Collapsed; });
    }
    void UpdateHero()
    {
        if (studio == null) return;
        int ix = activeIndex;
        bool hasPanel = tab >= 0;
        stageArea.Margin = new Thickness(28, 70, hasPanel ? 386 : 28, 188);

        blurb.MaxWidth = Math.Max(305, studio.ActualWidth - (hasPanel ? 500 : 175));
        pinButton.Foreground = prefs.Pinned.Contains(prefs.Style) ? Brush("#FFC47D") : Brushes.White;
        pinButton.ToolTip = prefs.Pinned.Contains(prefs.Style) ? "Unpin from tray" : "Pin to tray";
        if (currentHero != prefs.Style)
        {
            bool first = currentHero == ""; int way = Math.Sign(ix - shownIndex); if (Math.Abs(ix - shownIndex) == Styles.Length - 1) way = -way;
            currentHero = prefs.Style; shownIndex = ix;
            backdrop.Background = hero.Background; hero.Background = Sky(ix);
            if (!first)
            {
                backdrop.To(OpacityProperty, 0, .7, 1);
                stageShift.To(TranslateTransform.XProperty, 0, .6, way * 70); sample!.To(OpacityProperty, 1, .4, 0);
                blurb.To(OpacityProperty, 1, .5, 0); category.To(OpacityProperty, 1, .4, 0);
            }
            headline.Text = prefs.Style;
            category.Text = ix switch { < 5 => "Lyric lines", < 13 => "Kinetic type", < 18 => "Motion scenes", _ => "Interactive" };
            blurb.Text = Captions[ix];
            for (int j = 0; j < Styles.Length; j++)
            {
                tileFrames[j].BorderBrush = ix == j ? Brushes.White : Brush("#1FFFFFFF");
                badges[j].To(OpacityProperty, ix == j ? 1 : 0, .25);
                var dot = (Border)((Button)dots.Children[j]).Content;
                dot.To(WidthProperty, ix == j ? 22 : 7, .4); dot.To(OpacityProperty, ix == j ? 1 : .33, .3);
            }
        }
        sample?.InvalidateVisual();
    }
    void UpdateSource()
    {
        if (studio == null) return;
        sourceInfo.Text = clock.IsRunning ? "Preview playing" : title == "" ? "Sample lyrics" : cues.Length == 0 ? (pending != null ? "Finding lyrics…" : online ? (message == NetworkBlocks ? "Lyric sites blocked on this network" : "Lyrics unavailable · Sample preview") : "Sample preview  ·  " + title) : title + "  ·  " + artist;
        sourceInfo.ToolTip = online && cues.Length == 0 ? detail : sourceInfo.Text;
        findButton.Content = online ? "Online on" : "Find lyrics";
        findButton.ToolTip = online ? "Titles and artists are sent to LRCLIB and NetEase. Click to turn off." : "Look lyrics up on LRCLIB and NetEase";
        playerButton.Content = clock.IsRunning ? "Back to live" : "Preview";
    }
    void Options(object s, RoutedEventArgs e)
    {
        if (studio != null) { if (studio.WindowState == WindowState.Minimized) studio.WindowState = WindowState.Normal; studio.Activate(); return; }
        tab = -1; currentHero = ""; returnToPlayer = false; panelOpen = false; hovered = null;
        var bounds = SystemParameters.WorkArea;
        studio = new Window
        {
            Title = "Luma Lyrics",
            Width = Math.Min(1460, bounds.Width * .94),
            Height = Math.Min(930, bounds.Height * .93),
            MinWidth = Math.Min(900, bounds.Width * .94),
            MinHeight = Math.Min(610, bounds.Height * .93),
            Background = Brushes.Black,
            Foreground = Brushes.White,
            WindowStyle = WindowStyle.None,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.CanResize
        };
        WindowChrome.SetWindowChrome(studio, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });
        int round = 2; DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(studio).EnsureHandle(), 33, ref round, sizeof(int));
        var root = new Grid { Background = Brushes.Black, ClipToBounds = true }; studio.Content = root;
        var body = new StackPanel();
        gallery = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false, PanningMode = PanningMode.VerticalOnly };
        root.Children.Add(gallery); Glide.Smooth(gallery);
        var heroGrid = new Grid();
        backdrop = new Border { Opacity = 0, IsHitTestVisible = false }; heroGrid.Children.Add(backdrop);
        hero = new Border { Child = heroGrid, Height = 630 };
        body.Children.Add(hero);
        stageArea = new Grid();
        sample = new LyricView { Host = this, Sample = true, Margin = new Thickness(76, 10, 76, 10), RenderTransform = stageShift = new TranslateTransform() };
        stageArea.Children.Add(sample);
        foreach (int sign in new[] { -1, 1 })
        {
            var arrow = SymbolButton(sign < 0 ? "\uE76B" : "\uE76C", sign < 0 ? "Previous style" : "Next style", () => Pick(activeIndex + sign));
            arrow.FontSize = 30; arrow.Width = 50; arrow.Height = 70; arrow.Opacity = .84;
            arrow.HorizontalAlignment = sign < 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            arrow.VerticalAlignment = VerticalAlignment.Center; stageArea.Children.Add(arrow);
        }
        heroGrid.Children.Add(stageArea);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(48, 0, 0, 42) };
        category = Label("", 13, "#C9C5CE", true);
        headline = new Headline { Margin = new Thickness(-3, 0, 0, 2), HorizontalAlignment = HorizontalAlignment.Left };
        blurb = Label("", 15, "#D4D4D8");
        info.Children.Add(category); info.Children.Add(headline); info.Children.Add(blurb);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-2, 15, 0, 0) };
        var open = Ghost("Floating player", () => { returnToPlayer = true; studio?.Close(); });
        open.Background = Brushes.White; open.Foreground = Brushes.Black; open.Padding = new Thickness(20, 11, 20, 11); open.FontWeight = FontWeights.SemiBold;
        actions.Children.Add(open);
        pinButton = SymbolButton("\uE718", "Pin to tray", () =>
        {
            if (!prefs.Pinned.Remove(prefs.Style)) prefs.Pinned.Add(prefs.Style); Apply(true); UpdateHero();
        });
        actions.Children.Add(Glass(pinButton));
        actions.Children[1].SetValue(MarginProperty, new Thickness(8, 0, 6, 0)); playerButton = Ghost("Preview", () => { PreviewSong(this, new RoutedEventArgs()); UpdateSource(); }); actions.Children.Add(playerButton);
        info.Children.Add(actions); heroGrid.Children.Add(info);
        dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 13) };
        heroGrid.Children.Add(dots);
        var library = new StackPanel { Margin = new Thickness(32, 0, 32, 40) }; body.Children.Add(library);
        var row = new DockPanel { Margin = new Thickness(10, 19, 10, 13) };
        var all = Label("All styles", 26, "#FFFFFF", true); all.FontFamily = new FontFamily(Shape.Display); DockPanel.SetDock(all, Dock.Left); row.Children.Add(all);
        sourceInfo = Label("", 13, "#8B8B93"); saveNotice = sourceInfo; sourceInfo.TextAlignment = TextAlignment.Right; sourceInfo.TextTrimming = TextTrimming.CharacterEllipsis; sourceInfo.TextWrapping = TextWrapping.NoWrap; sourceInfo.Margin = new Thickness(20, 0, 0, 0);
        row.Children.Add(sourceInfo); library.Children.Add(row);
        cards = new UniformGrid { Columns = 5 }; library.Children.Add(cards);
        tileFrames.Clear(); badges.Clear();
        for (int i = 0; i < Styles.Length; i++)
        {
            int n = i;
            var dot = Ghost("", () => Pick(n)); dot.Padding = new Thickness(4, 7, 4, 7); dot.Margin = new Thickness(1, 0, 1, 0);
            dot.Content = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = Brushes.White, Opacity = .33 }; dot.ToolTip = Styles[n]; dots.Children.Add(dot);
            var tile = new StackPanel { Margin = new Thickness(9, 6, 9, 13), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            var artboard = new Grid { Height = 156, ClipToBounds = true };
            var thumb = new LyricView { Host = this, Tile = Styles[n], Margin = new Thickness(13, 19, 13, 15), ClipToBounds = true };
            artboard.Children.Add(thumb);
            var badge = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(16), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), Opacity = 0, Child = Label("✓  Selected", 11, "#0B0A0D", true) };
            artboard.Children.Add(badge); badges.Add(badge);
            var frame = new Border { Background = Sky(n, true), CornerRadius = new CornerRadius(20), Child = artboard, BorderThickness = new Thickness(1.5), RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform() };
            tileFrames.Add(frame); tile.Children.Add(frame);
            var name = Label(Styles[n], 15, "#FFFFFF", true); name.Margin = new Thickness(4, 8, 0, 0); tile.Children.Add(name);
            tile.MouseLeftButtonUp += (_, _) => Pick(n);
            void Hover(bool on)
            {
                // The card under the pointer plays; the rest hold a still frame.
                if (on) { if (hovered != null) { hovered.Live = false; hovered.InvalidateVisual(); } hovered = thumb; } else if (hovered == thumb) hovered = null;
                thumb.Live = on; thumb.InvalidateVisual();
                foreach (var axis in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) ((ScaleTransform)frame.RenderTransform).To(axis, on ? 1.035 : 1, .35, null, on ? Glide.Pop : null);
            }
            tile.MouseEnter += (_, _) => Hover(true); tile.MouseLeave += (_, _) => Hover(false);
            cards.Children.Add(tile);
        }
        var top = new Grid { Height = 66, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Margin = new Thickness(10, 0, 10, 0) };
        root.Children.Add(top);
        top.MouseLeftButtonDown += (_, evt) => { if (evt.ClickCount == 2) MaximizeStudio(); else if (evt.LeftButton == MouseButtonState.Pressed) studio?.DragMove(); };
        var brand = Label("Luma", 21, "#FFFFFF", true); brand.FontWeight = FontWeights.Bold; brand.FontFamily = new FontFamily(Shape.Display); brand.Margin = new Thickness(14, 0, 0, 0); brand.HorizontalAlignment = HorizontalAlignment.Left; top.Children.Add(brand);
        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        nav = tabs.Select((name, i) => Ghost(name, () => Tab(i))).ToArray();
        foreach (var b in nav) strip.Children.Add(b);
        mark = new Border { Background = Brush("#30FFFFFF"), CornerRadius = new CornerRadius(17), HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Opacity = 0, RenderTransform = markShift = new TranslateTransform() };
        var bar = new Grid(); bar.Children.Add(mark); bar.Children.Add(strip);
        var pill = Glass(bar); pill.VerticalAlignment = VerticalAlignment.Center; pill.HorizontalAlignment = HorizontalAlignment.Center; top.Children.Add(pill);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var files = new StackPanel { Orientation = Orientation.Horizontal };
        findButton = Ghost("Find lyrics", () => { Online(this, new RoutedEventArgs()); UpdateSource(); }); files.Children.Add(findButton);
        files.Children.Add(SymbolButton("\uE8E5", "Open LRC or YRC", () => Import(this, new RoutedEventArgs())));
        right.Children.Add(Glass(files));
        right.Children.Add(SymbolButton("\uE921", "Minimize", () => studio.WindowState = WindowState.Minimized));
        right.Children.Add(SymbolButton("\uE922", "Maximize or restore", MaximizeStudio));
        right.Children.Add(SymbolButton("\uE8BB", "Close", () => studio.Close()));
        top.Children.Add(right);
        page = new StackPanel { Margin = new Thickness(3, 4, 4, 5) };
        scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly };
        scroll.Resources[typeof(ScrollBar)] = FindResource("Bar"); Glide.Smooth(scroll);
        pop = Glass(scroll, 26); pop.Visibility = Visibility.Collapsed; pop.RenderTransformOrigin = new Point(.8, 0);
        popShift = new TranslateTransform(); pop.RenderTransform = new TransformGroup { Children = { new ScaleTransform(), popShift } }; pop.Width = 356; pop.Margin = new Thickness(0, 68, 21, 22); pop.Padding = new Thickness(19, 14, 12, 16);
        pop.VerticalAlignment = VerticalAlignment.Top; pop.HorizontalAlignment = HorizontalAlignment.Right;
        pop.Background = Brush("#F0141218"); root.Children.Add(pop);
        heroGrid.MouseLeftButtonDown += (_, evt) => { if (tab >= 0) Tab(tab); };
        gallery.ScrollChanged += (_, ev) => { if (ev.VerticalChange != 0) top.Background = gallery.VerticalOffset > 40 ? Brush("#EB000000") : Brushes.Transparent; };
        studio.SizeChanged += (_, _) =>
        {
            if (studio == null) return;
            hero.Height = Math.Clamp(studio.ActualHeight * .74, Math.Min(490, studio.ActualHeight * .92), 1200);
            pop.MaxHeight = Math.Max(240, studio.ActualHeight - 90);
            cards.Columns = Math.Clamp((int)(studio.ActualWidth / 245), 2, 8);
            pill.Margin = new Thickness(0, 0, studio.ActualWidth < 1030 ? 145 : 0, 0);
            UpdateHero();
        };
        studio.KeyDown += (_, ev) =>
        {
            if (ev.OriginalSource is TextBox or ComboBox or Slider) return;
            if (ev.Key == Key.Escape) { if (tab >= 0) Tab(tab); else if (studio.WindowState == WindowState.Maximized) MaximizeStudio(); }
            if (ev.Key == Key.Right || ev.Key == Key.Left) Pick(activeIndex + (ev.Key == Key.Right ? 1 : -1));
        };
        studio.Closed += (_, _) =>
        {
            studio = null; saveNotice = null; page = null; sample = null; scroll = null; nav = [];
            if (returnToPlayer) RestorePlayer(); else if (desktop && !exiting) { fromGallery = true; Tuck(); }
        };
        RefreshStudio(); UpdateSource();
        Hide(); studio.Show(); studio.Activate();
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    void MaximizeStudio()
    {
        if (studio != null) studio.WindowState = studio.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
