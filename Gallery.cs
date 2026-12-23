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
        "Three lines of lyrics with a warm accent on the current word.",
        "A single line with a progress bar that follows your voice.",
        "Soft, rising lines marked by a ribbon of colour.",
        "Follow the conversation in alternating chat bubbles.",
        "A changing symbol sits above the line as each word lights up.",
        "Step through the words with a bold, tilted lens.",
        "A magnified word with a little illustration alongside it.",
        "Watch each line appear at a blinking cursor.",
        "A typewriter with a changing symbol at the end of the line.",
        "One word at a time, set in oversized capitals.",
        "Big, rhythmic type with an illustrated accent.",
        "The current word takes centre stage between its neighbours.",
        "Three rolling windows reveal a phrase at a time.",
        "Read ahead as the whole verse rises through the centre.",
        "Lines drift sideways at different speeds as you sing.",
        "Follow a branching path that lights up with the song.",
        "Connect the stars one word at a time.",
        "Each word adds a spoke to a web of light.",
        "Move your pointer through a spinning disc of light.",
        "A bloom of moving particles that responds to your pointer."
    };
    static readonly string[][] Skies = [
        ["200B32","541356","CA306C","FF985F"],
        ["07142A","113D63","227A9C","E3B88A"],
        ["051E26","0E5554","28A383","DAE880"],
        ["210E26","6D2641","D5574A","FFBB7C"],
        ["070D20","1C2048","634895","DDA3CF"],
        ["120922","5E145D","D32F68","FF9A56"]
    ];
    readonly Dictionary<(int, bool), ImageBrush> skies = new();
    ImageBrush Sky(int index, bool small = false)
    {
        int n = index % Skies.Length;
        if (skies.TryGetValue((n, small), out var cached)) return cached;
        int w = small ? 360 : 1440, h = small ? 215 : 690;
        var stops = Skies[n].Select(x => System.Convert.ToInt32(x, 16)).ToArray();
        var pixels = new int[w * h];
        var rnd = new Random(401);
        for (int y = 0; y < h; y++)
        {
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
        }
        var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
        bitmap.Freeze(); var brush = new ImageBrush(bitmap) { Stretch = Stretch.Fill }; brush.Freeze();
        skies[(n, small)] = brush; return brush;
    }
    Border pop = null!, hero = null!;
    Grid stageArea = null!;
    TextBlock headline = null!, category = null!, blurb = null!, sourceInfo = null!;
    Button pinButton = null!, findButton = null!, playerButton = null!;
    UniformGrid cards = null!;
    ScrollViewer gallery = null!;
    StackPanel dots = null!;
    readonly List<Border> tileFrames = [];
    readonly List<Border> badges = [];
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
        Background = Brush("#AE15111D"),
        BorderBrush = Brush("#32FFFFFF"),
        BorderThickness = new Thickness(1),
        Padding = new Thickness(3)
    };
    void Pick(int index)
    {
        prefs.Style = Styles[(index + Styles.Length) % Styles.Length];
        Apply(true); UpdateHero(); gallery.ScrollToTop();
    }
    void Tab(int n) { tab = tab == n ? -1 : n; RefreshStudio(); scroll?.ScrollToTop(); gallery.ScrollToTop(); }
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
            currentHero = prefs.Style;
            hero.Background = Sky(ix);
            headline.Text = prefs.Style;
            category.Text = ix switch { < 5 => "Lyric lines", < 13 => "Kinetic type", < 18 => "Motion scenes", _ => "Interactive" };
            blurb.Text = Captions[ix];
            for (int j = 0; j < Styles.Length; j++)
            {
                tileFrames[j].BorderBrush = ix == j ? Brushes.White : Brush("#25FFFFFF");
                badges[j].Visibility = ix == j ? Visibility.Visible : Visibility.Collapsed;
                ((Button)dots.Children[j]).Opacity = ix == j ? 1 : .33;
            }
        }
        sample?.InvalidateVisual();
    }
    void UpdateSource()
    {
        if (studio == null) return;
        sourceInfo.Text = clock.IsRunning ? "Preview playing" : title == "" ? "Sample lyrics" : cues.Length == 0 ? (pending != null ? "Finding lyrics…" : online ? "Lyrics unavailable · Sample preview" : "Sample preview  ·  " + title) : title + "  ·  " + artist;
        sourceInfo.ToolTip = online && cues.Length == 0 ? detail : sourceInfo.Text;
        findButton.Content = online ? "Online on" : "Find lyrics";
        findButton.ToolTip = online ? "Turn off online lookup" : "Enable automatic lyric lookup";
        playerButton.Content = clock.IsRunning ? "Back to live" : "Preview";
    }
    void Options(object s, RoutedEventArgs e)
    {
        if (studio != null) { if (studio.WindowState == WindowState.Minimized) studio.WindowState = WindowState.Normal; studio.Activate(); return; }
        tab = -1; currentHero = ""; returnToPlayer = false;
        var bounds = SystemParameters.WorkArea;
        studio = new Window
        {
            Title = "Luma Lyrics",
            Width = Math.Min(1460, bounds.Width * .94),
            Height = Math.Min(930, bounds.Height * .93),
            MinWidth = 900,
            MinHeight = 610,
            Background = Brushes.Black,
            Foreground = Brushes.White,
            WindowStyle = WindowStyle.None,
            FontFamily = new FontFamily("Segoe UI"),
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.CanResize
        };
        WindowChrome.SetWindowChrome(studio, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });
        var root = new Grid { Background = Brushes.Black, ClipToBounds = true }; studio.Content = root;
        var body = new StackPanel();
        gallery = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false };
        root.Children.Add(gallery);
        var heroGrid = new Grid();
        hero = new Border { Child = heroGrid, Height = 630 };
        body.Children.Add(hero);
        stageArea = new Grid();
        sample = new LyricView { Host = this, Sample = true, Margin = new Thickness(76, 10, 76, 10), ClipToBounds = true };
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
        category = Label("", 14, "#DFD3EA");
        headline = Label("", 43, "#FFFFFF", true); headline.FontFamily = new FontFamily("Georgia"); headline.Margin = new Thickness(0, 0, 0, 4);
        blurb = Label("", 15, "#FAF4FE");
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
        playerButton = Ghost("Preview", () => { PreviewSong(this, new RoutedEventArgs()); UpdateSource(); }); actions.Children.Add(playerButton);
        info.Children.Add(actions); heroGrid.Children.Add(info);
        dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 13) };
        heroGrid.Children.Add(dots);
        var library = new StackPanel { Margin = new Thickness(32, 0, 32, 40) }; body.Children.Add(library);
        var row = new DockPanel { Margin = new Thickness(10, 19, 10, 13) };
        var all = Label("All styles", 24, "#FFFFFF", true); DockPanel.SetDock(all, Dock.Left); row.Children.Add(all);
        sourceInfo = Label("", 13, "#CDC2D6"); saveNotice = sourceInfo; sourceInfo.TextAlignment = TextAlignment.Right; sourceInfo.TextTrimming = TextTrimming.CharacterEllipsis; sourceInfo.TextWrapping = TextWrapping.NoWrap; sourceInfo.Margin = new Thickness(20, 0, 0, 0);
        row.Children.Add(sourceInfo); library.Children.Add(row);
        cards = new UniformGrid { Columns = 5 }; library.Children.Add(cards);
        tileFrames.Clear(); badges.Clear();
        for (int i = 0; i < Styles.Length; i++)
        {
            int n = i;
            var dot = Ghost("", () => Pick(n)); dot.Padding = new Thickness(4, 7, 4, 7); dot.Margin = new Thickness(1, 0, 1, 0);
            dot.Content = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Brushes.White }; dot.ToolTip = Styles[n]; dots.Children.Add(dot);
            var tile = new StackPanel { Margin = new Thickness(9, 6, 9, 13), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            var artboard = new Grid { Height = 156, ClipToBounds = true };
            var thumb = new LyricView { Host = this, Tile = Styles[n], Margin = new Thickness(13, 19, 13, 15), ClipToBounds = true };
            artboard.Children.Add(thumb);
            var badge = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(16), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), Child = Label("✓  Selected", 11, "#170E1B", true) };
            artboard.Children.Add(badge); badges.Add(badge);
            var frame = new Border { Background = Sky(n, true), CornerRadius = new CornerRadius(20), Child = artboard, BorderThickness = new Thickness(2) };
            tileFrames.Add(frame); tile.Children.Add(frame);
            var name = Label(Styles[n], 15, "#FCF7FF", true); name.Margin = new Thickness(4, 8, 0, 0); tile.Children.Add(name);
            tile.MouseLeftButtonUp += (_, _) => Pick(n);
            tile.MouseEnter += (_, _) => frame.Opacity = .82; tile.MouseLeave += (_, _) => frame.Opacity = 1;
            cards.Children.Add(tile);
        }
        var top = new Grid { Height = 66, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Margin = new Thickness(10, 0, 10, 0) };
        root.Children.Add(top);
        top.MouseLeftButtonDown += (_, evt) => { if (evt.ClickCount == 2) MaximizeStudio(); else if (evt.LeftButton == MouseButtonState.Pressed) studio?.DragMove(); };
        var brand = Label("Luma", 21, "#FFFFFF", true); brand.Margin = new Thickness(14, 0, 0, 0); brand.HorizontalAlignment = HorizontalAlignment.Left; top.Children.Add(brand);
        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        nav = tabs.Select((name, i) => Ghost(name, () => Tab(i))).ToArray();
        foreach (var b in nav) strip.Children.Add(b);
        var pill = Glass(strip); pill.VerticalAlignment = VerticalAlignment.Center; pill.HorizontalAlignment = HorizontalAlignment.Center; top.Children.Add(pill);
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
        scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        pop = Glass(scroll, 26); pop.Width = 356; pop.Margin = new Thickness(0, 68, 21, 22); pop.Padding = new Thickness(19, 14, 12, 16);
        pop.VerticalAlignment = VerticalAlignment.Top; pop.HorizontalAlignment = HorizontalAlignment.Right;
        pop.Background = Brush("#E1201823"); root.Children.Add(pop);
        heroGrid.MouseLeftButtonDown += (_, evt) => { if (tab >= 0) Tab(tab); };
        gallery.ScrollChanged += (_, ev) => { if (ev.VerticalChange != 0) top.Background = gallery.VerticalOffset > 40 ? Brush("#EB09070D") : Brushes.Transparent; };
        studio.SizeChanged += (_, _) =>
        {
            if (studio == null) return;
            hero.Height = Math.Clamp(studio.ActualHeight * .74, 490, 850);
            pop.MaxHeight = Math.Max(320, studio.ActualHeight - 100);
            cards.Columns = studio.ActualWidth >= 1200 ? 5 : studio.ActualWidth >= 1010 ? 4 : 3;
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
            if (returnToPlayer) RestorePlayer(); else if (desktop && !exiting) Close();
        };
        RefreshStudio(); UpdateSource();
        Hide(); studio.Show(); studio.Activate();
    }
    void MaximizeStudio()
    {
        if (studio != null) studio.WindowState = studio.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
