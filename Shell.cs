using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Forms = System.Windows.Forms;

namespace Luma;

/// <summary>Luma's main window: a sidebar with Now Playing, Looks, Desktop, Timing and General.</summary>
public partial class Player
{
    // ---- colours and parts -------------------------------------------------------------------------------------
    /// <summary>Window colours. They follow the Windows light or dark setting, and Now Playing is always on the album's colours.</summary>
    sealed record Tones(string Page, string Side, string Card, string Edge, string Text, string Sub, string Chosen, string Fill, string Raised, string Link);
    static readonly Tones Day = new("#F5F5F7", "#ECECEF", "#FFFFFF", "#E3E3E8", "#1D1D1F", "#5F5F65", "#15000000", "#E6E6EA", "#FFFFFF", "#0A5CBD");
    static readonly Tones Night = new("#1C1C1E", "#252528", "#2C2C2E", "#3D3D41", "#F5F5F7", "#AEAEB4", "#22FFFFFF", "#3A3A3D", "#6A6A70", "#6CB4FF");
    static readonly Tones Glass = new("#00000000", "#85081E26", "#29FFFFFF", "#29FFFFFF", "#FFFFFF", "#D2FFFFFF", "#2EFFFFFF", "#29FFFFFF", "#FFFFFF", "#FFFFFF");
    Tones tone = Day;
    static bool DarkWindows() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
    static readonly FontFamily Glyphs = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    readonly string[] tabs = ["Now Playing", "Looks", "Desktop", "Timing", "General", "Themes"];
    /// <summary>The order in the sidebar.</summary>
    static readonly int[] order = [0, 5, 1, 2, 3, 4];
    static readonly string[] tabIcons = ["\uE8D6", "\uE8D2", "\uE7F4", "\uE916", "\uE713", "\uE790"];

    Window? studio; Grid? shell; StackPanel? page; ScrollViewer? scroll; Vista? scene2; LyricView? sample, hovered; TextBlock? saveNotice;
    int tab; bool returnToPlayer, more; string mood = "All";
    StackPanel side = null!; Grid nowPage = null!; Button[] nav = [];
    TextBlock nowSong = null!, nowBy = null!, nowAt = null!, nowLength = null!, noticeTitle = null!, noticeText = null!; Border nowArt = null!, nowDone = null!, nowRail = null!; Button noticeButton = null!, lookButton = null!, wallButton = null!; StackPanel notice = null!;
    Action noticeRun = () => { };
    readonly List<(string Name, Border Ring, UIElement Tick)> lookCards = new();

    TextBlock Label(string text, double size = 14, string hex = "#FFFFFF", bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = Brush(hex), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
    };
    TextBlock Glyph(string code, double size = 16, string? hex = null) { var x = new TextBlock { Text = code, FontFamily = Glyphs, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; if (hex != null) x.Foreground = Brush(hex); return x; }
    static StackPanel Across(double gap, params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (FrameworkElement x in items) { if (p.Children.Count > 0) x.Margin = new Thickness(gap, 0, 0, 0); p.Children.Add(x); }
        return p;
    }
    Button Flat(object content, Action run, string back = "#00FFFFFF", string? ink = null, double radius = 10, double height = 36)
    {
        ink ??= tone.Text; var c = ((SolidColorBrush)Brush(ink)).Color;
        var b = new Button
        {
            Style = (Style)FindResource("Flat"), Content = content, Background = Brush(back), Foreground = Brush(ink), Tag = Cut(radius), Height = height,
            // The hover tint goes the way of the text, so it shows on light and dark alike.
            BorderBrush = c.R + c.G + c.B > 380 ? Brushes.White : Brushes.Black
        };
        b.Click += (_, _) => run(); return b;
    }
    CheckBox Switch(string name, bool on, Action<bool> set)
    {
        var x = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = on, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(x, name);
        // Set in place rather than by the template, so a page that is built again does not slide every switch into position.
        x.ApplyTemplate(); var slot = new TranslateTransform(on ? 18 : 0, 0); ((FrameworkElement)x.Template.FindName("knob", x)).RenderTransform = slot; var lit = (FrameworkElement)x.Template.FindName("lit", x); lit.Opacity = on ? 1 : 0;
        // Checked rather than Click, because assistive tools flip a switch without clicking it.
        x.Checked += Flip; x.Unchecked += Flip; return x;
        void Flip(object o, RoutedEventArgs e) { bool now = x.IsChecked == true; slot.To(TranslateTransform.XProperty, now ? 18 : 0, .22); lit.To(OpacityProperty, now ? 1 : 0, .18); set(now); }
    }
    Slider Dial(string name, double value, double min, double max, double step, Action<double> set, double width = 190)
    {
        var s = new Slider { Style = (Style)FindResource("Slide"), Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 5, Width = width, Background = Brush(tone.Fill), Foreground = Brush(Acid), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(s, name); s.ValueChanged += (_, _) => set(Math.Round(s.Value, 1)); return s;
    }
    Border Segments(string[] names, int current, Action<int> pick, FontFamily[]? faces = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < names.Length; i++)
        {
            int n = i; var b = Flat(names[i], () => pick(n), n == current ? tone.Raised : "#00FFFFFF", null, 8, 30); b.Padding = new Thickness(15, 0, 15, 0); b.FontSize = 13; b.FontWeight = n == current ? FontWeights.SemiBold : FontWeights.Medium;
            if (faces != null) b.FontFamily = faces[i]; AutomationProperties.SetName(b, names[i] + (n == current ? ", selected" : "")); row.Children.Add(b);
        }
        return new Border { Child = row, Background = Brush(tone.Fill), CornerRadius = Cut(10.5), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }

    // ---- window ------------------------------------------------------------------------------------------------
    void Options(object s, RoutedEventArgs e) => OpenShell();
    void OpenShell(int at = -1)
    {
        if (studio != null)
        {
            if (studio.WindowState == WindowState.Minimized) studio.WindowState = WindowState.Normal;
            if (at >= 0) Go(at); studio.Activate(); return;
        }
        returnToPlayer = false; hovered = null; if (at >= 0) tab = at;
        var bounds = SystemParameters.WorkArea;
        studio = new Window
        {
            Title = "Luma", Width = Math.Min(1280, bounds.Width * .92), Height = Math.Min(820, bounds.Height * .92), MinWidth = Math.Min(760, bounds.Width * .92), MinHeight = Math.Min(520, bounds.Height * .92),
            Background = Brushes.Black, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.CanResize, FontFamily = Shape.Sans, WindowStartupLocation = WindowStartupLocation.CenterScreen, UseLayoutRounding = true
        };
        WindowChrome.SetWindowChrome(studio, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });
        Corners();
        TextOptions.SetTextFormattingMode(studio, TextFormattingMode.Ideal);
        studio.Content = shell = new Grid { ClipToBounds = true };
        studio.SizeChanged += (_, _) => { DropStage(); Fit(); };
        studio.StateChanged += (_, _) => { if (shell != null) shell.Margin = new Thickness(studio?.WindowState == WindowState.Maximized ? 7 : 0); Pace(); };
        studio.KeyDown += (_, ev) =>
        {
            if (ev.OriginalSource is TextBox or ComboBox or Slider) return;
            if (ev.Key == Key.Escape) { if (studio.WindowState == WindowState.Maximized) MaximizeStudio(); else if (tab != 0) Go(0); }
            if (Keyboard.Modifiers == ModifierKeys.Control && ev.Key is >= Key.D1 and <= Key.D6) Go(order[ev.Key - Key.D1]);
        };
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += ThemeChanged;
        studio.Closed += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= ThemeChanged;
            studio = null; shell = null; saveNotice = null; page = null; sample = null; scene2 = null; scroll = null; hovered = null; nav = []; lookCards.Clear(); lookGrid = null; themeGrid = null;
            if (returnToPlayer) RestorePlayer(); else if (desktop && !exiting) { fromGallery = true; Tuck(); }
        };
        Build(); Hide(); studio.Show(); studio.Activate(); After(1500, () => WarmLooks());
    }
    void ThemeChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e) { if (e.Category == Microsoft.Win32.UserPreferenceCategory.General) Dispatcher.BeginInvoke(RefreshStudio); }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    void Corners() { int round = worn.Round ? 2 : 1; DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(studio!).EnsureHandle(), 33, ref round, sizeof(int)); }
    void MaximizeStudio()
    {
        if (studio != null) studio.WindowState = studio.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    void Build()
    {
        if (shell == null) return; DropStage();
        scene2 = new Vista(); scene2.Lyrics.Host = this; scene2.Lyrics.Sample = true; sample = scene2.Lyrics; sample.VerticalAlignment = VerticalAlignment.Stretch;
        sample.SizeChanged += (_, _) => TrimStage();
        nowPage = NowPlaying();
        page = new StackPanel(); scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly, Focusable = false };
        scroll.Resources[typeof(ScrollBar)] = FindResource("Bar"); Glide.Smooth(scroll);
        side = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        Go(tab, false);
    }
    /// <summary>Lays out the sidebar and window buttons again, in the colours of the page being shown.</summary>
    void Frame()
    {
        shell!.Children.Clear(); foreach (var x in new FrameworkElement[] { nowPage, scroll!, side }) if (x.Parent is System.Windows.Controls.Panel old) old.Children.Remove(x); else if (x.Parent is Border b) b.Child = null;
        if (scene2!.Parent is System.Windows.Controls.Panel p) p.Children.Remove(scene2);
        shell.Children.Add(scene2);
        var body = new Grid(); body.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); body.ColumnDefinitions.Add(new());
        var drag = new Border { Background = Brushes.Transparent, Height = 44, VerticalAlignment = VerticalAlignment.Top };
        var bar = new Grid { Background = Brush(tone.Side) }; bar.MouseLeftButtonDown += Hold;
        side.Children.Clear(); side.Margin = new Thickness(12, 20, 12, 12); side.Width = 188;
        var brand = Headline("Luma", 19, tone.Text); brand.TextWrapping = TextWrapping.NoWrap; brand.Margin = new Thickness(11, 0, 0, 16); side.Children.Add(brand);
        nav = tabs.Select((name, i) =>
        {
            var text = Label(name, 14, tone.Text); text.FontWeight = i == tab ? FontWeights.SemiBold : FontWeights.Medium; var icon = Glyph(tabIcons[i], 16); icon.Width = 20;
            var b = Flat(Across(11, icon, text), () => Go(i), i == tab ? tone.Chosen : "#00FFFFFF", tone.Text, 9, 38); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(10, 0, 10, 0); b.Margin = new Thickness(0, 0, 0, 3);
            AutomationProperties.SetName(b, name); b.ToolTip = null; return b;
        }).ToArray();
        foreach (int n in order) side.Children.Add(nav[n]);
        bar.Children.Add(side); bar.Children.Add(PlayerButton()); body.Children.Add(bar);
        var room = new Grid(); Grid.SetColumn(room, 1); room.Children.Add(scroll!); room.Children.Add(nowPage); room.Children.Add(drag); drag.MouseLeftButtonDown += Hold; body.Children.Add(room);
        if (tab != 0) room.Background = Brush(tone.Page);
        scroll!.Margin = new Thickness(0, 38, 0, 0);
        shell.Children.Add(body);
        Button Edge(string code, string name, Action run) { var b = Flat(Glyph(code, 10), run, "#00FFFFFF", tab == 0 ? SceneInk(true) : tone.Text, 0, 36); b.Width = 46; b.Padding = new Thickness(0); b.ToolTip = name; AutomationProperties.SetName(b, name); WindowChrome.SetIsHitTestVisibleInChrome(b, true); return b; }
        var edges = Across(0, Edge("\uE921", "Minimize", () => studio!.WindowState = WindowState.Minimized), Edge("\uE922", "Maximize or restore", MaximizeStudio), Edge("\uE8BB", "Close", () => studio?.Close()));
        edges.HorizontalAlignment = HorizontalAlignment.Right; edges.VerticalAlignment = VerticalAlignment.Top; shell.Children.Add(edges);
        Fit();
        void Hold(object o, MouseButtonEventArgs ev) { if (ev.ClickCount == 2) MaximizeStudio(); else if (ev.LeftButton == MouseButtonState.Pressed) studio?.DragMove(); }
    }
    bool narrow;
    void Fit()
    {
        if (studio == null || shell == null || side == null) return;
        narrow = studio.ActualWidth is > 0 and < 940;
        side.Width = narrow ? 42 : 188; playerText.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible; playerButton!.Padding = new Thickness(10, 0, narrow ? 10 : 12, 0); playerShown = ""; ShowPlayer();
        ((TextBlock)side.Children[0]).Visibility = narrow ? Visibility.Hidden : Visibility.Visible;
        foreach (var b in nav) { ((StackPanel)b.Content).Children[1].Visibility = narrow ? Visibility.Collapsed : Visibility.Visible; b.ToolTip = narrow ? AutomationProperties.GetName(b) : null; }
        double left = narrow ? 66 : 212, tall = studio.ActualHeight;
        sample!.Margin = new Thickness(left + 6, 44, 24, 118); sample.Height = double.NaN;
        nowSong.MaxWidth = nowBy.MaxWidth = Math.Clamp(studio.ActualWidth - left - 470, 90, 330);
        nowRail.Width = Math.Clamp(studio.ActualWidth - left - 560, 60, 330);
        if (tab is 1 or 5 && page?.Children.OfType<UniformGrid>().FirstOrDefault() is { } grid) grid.Columns = Math.Clamp((int)((studio.ActualWidth - left - 60) / 270), 1, 5);
    }
    void Go(int n) => Go(n, true);
    void Go(int n, bool animate)
    {
        Calm(); if (tab != n) DropStage(); bool same = tab == n; tab = n; hovered = null; if (shell == null) return;
        tone = tab == 0 ? Glassy : room ?? (DarkWindows() ? Night : Day);
        Frame(); nowPage.Visibility = scene2!.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed; scroll!.Visibility = tab == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (tab != 0) { Fill(); scroll.ScrollToTop(); }
        UpdateSource(); RefreshBackdrops(); Pace();
        if (!animate) return;
        nav[n].Focus(); if (same) return;
        FrameworkElement shown = tab == 0 ? nowPage : page!; var rise = new TranslateTransform(); shown.RenderTransform = rise; shown.To(OpacityProperty, 1, .28, 0); rise.To(TranslateTransform.YProperty, 0, .42, 14);
        if (tab == 0) sample!.To(OpacityProperty, 1, .4, 0);
    }
    /// <summary>Shows current settings after something outside the page changed them.</summary>
    void RefreshStudio()
    {
        if (studio == null) return;
        double at = scroll!.VerticalOffset; string held = Keyboard.FocusedElement is DependencyObject f && studio.IsKeyboardFocusWithin ? Known(f) : "";
        Go(tab, false); if (tab == 0) return;
        scroll.UpdateLayout(); scroll.ScrollToVerticalOffset(at);
        if (held != "") Find(page!)?.Focus();
        // The page is built again, so the keyboard goes back to the control it was on.
        static string Known(DependencyObject x) => AutomationProperties.GetName(x) is { Length: > 0 } name ? name.Split(',')[0] : (x as Button)?.Content as string ?? "";
        UIElement? Find(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i); if (child is Control { Focusable: true } c && Known(c) == held) return c;
                if (Find(child) is { } found) return found;
            }
            return null;
        }
    }
    /// <summary>Rebuilds the page once the switch that changed it has finished sliding.</summary>
    void Soon()
    {
        After(230, RefreshStudio);
    }
    void Fill()
    {
        page!.Children.Clear();
        page.MaxWidth = tab is 1 or 5 ? 1500 : 760; page.Margin = new Thickness(narrow ? 20 : 34, 8, narrow ? 20 : 34, 34);
        new Action[] { () => { }, LooksPage, DesktopPage, TimingPage, GeneralPage, ThemesPage }[tab](); Fit();
    }

    // ---- now playing -------------------------------------------------------------------------------------------
    Grid NowPlaying()
    {
        var g = new Grid(); tone = Glassy;
        noticeTitle = Headline("", 34, SceneInk(true)); noticeText = Label("", 16, "#D9" + SceneInk(true)[1..]); noticeText.Margin = new Thickness(0, 8, 0, 20); noticeText.MaxWidth = 460; noticeText.HorizontalAlignment = HorizontalAlignment.Left;
        noticeButton = Flat("", () => noticeRun(), Bright, "#1D1D1F", 13, 42); noticeButton.HorizontalAlignment = HorizontalAlignment.Left; noticeButton.Padding = new Thickness(18, 0, 18, 0);
        notice = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(52, 0, 40, 90) }; foreach (UIElement x in new UIElement[] { noticeTitle, noticeText, noticeButton }) notice.Children.Add(x); g.Children.Add(notice);
        nowArt = new Border { Width = 52, Height = 52, CornerRadius = Cut(13), Background = Brush("#2EFFFFFF"), Child = Glyph("\uE8D6", 20, "#FFFFFF") };
        nowSong = Label("", 15, "#FFFFFF", true); nowBy = Label("", 13, "#D9FFFFFF"); foreach (var x in new[] { nowSong, nowBy }) { x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; x.HorizontalAlignment = HorizontalAlignment.Left; }
        nowDone = new Border { Background = Brush(Bright), CornerRadius = Cut(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        nowRail = new Border { Height = 4, CornerRadius = Cut(2), Background = Brush("#40FFFFFF"), Child = nowDone, Width = 220, VerticalAlignment = VerticalAlignment.Center };
        nowAt = Label("", 11, "#D9FFFFFF"); nowLength = Label("", 11, "#D9FFFFFF"); nowAt.MinWidth = nowLength.MinWidth = 27;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(nowSong); words.Children.Add(nowBy); var time = Across(7, nowAt, nowRail, nowLength); time.Margin = new Thickness(0, 4, 0, 0); words.Children.Add(time);
        lookButton = Flat("", () => Go(1), "#29FFFFFF", "#FFFFFF", 14, 44); wallButton = Flat("", () => { prefs.Wallpaper = !prefs.Wallpaper; UpdateSource(); Gently(60); }, "#29FFFFFF", "#FFFFFF", 14, 44); foreach (var b in new[] { lookButton, wallButton }) b.Padding = new Thickness(15, 0, 15, 0);
        lookButton.ToolTip = "Change how the lyrics look";
        var bar = Across(13, nowArt, words, lookButton, wallButton); wallButton.Margin = new Thickness(8, 0, 0, 0);
        g.Children.Add(new Border { Child = bar, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, 26), Padding = new Thickness(11), CornerRadius = Cut(24), Background = Brush(worn.Classic ? "#E6101C22" : "#E6" + Glassy.Side[3..]), BorderBrush = Brush("#29FFFFFF"), BorderThickness = new Thickness(1) });
        return g;
    }
    string wallShown = "";
    void UpdateSource()
    {
        if (studio == null) return;
        ShowPlayer();
        if (tab != 0) return;
        nowSong.Text = title == "" ? "Nothing playing" : title; nowBy.Text = title == "" ? PlayHint : artist == "" ? "Now playing" : artist;
        nowArt.Background = Cover.Background ?? Brush("#2EFFFFFF"); nowArt.Child.Visibility = Cover.Background == null ? Visibility.Visible : Visibility.Hidden;
        nowAt.Text = TimeLabel(seconds); nowLength.Text = duration > 0 ? TimeLabel(duration) : "–:––"; double done = duration > 0 ? Math.Round(Math.Clamp(seconds / duration, 0, 1) * nowRail.Width) : 0; if (nowDone.Width != done) nowDone.Width = done;
        string key = prefs.Style + prefs.Wallpaper; if (key != wallShown || lookButton.Content is string)
        {
            wallShown = key; lookButton.Content = Across(8, Glyph("\uE8D2", 16), Label(prefs.Style, 14, "#FFFFFF", true));
            string ink = prefs.Wallpaper ? "#12323C" : "#FFFFFF"; wallButton.Background = Brush(prefs.Wallpaper ? Bright : "#29FFFFFF"); wallButton.Foreground = Brush(ink); wallButton.Content = Across(8, Glyph("\uE7F4", 16), Label("Desktop", 14, ink, true));
            wallButton.ToolTip = prefs.Wallpaper ? "Lyrics are on your desktop. Click to take them off." : "Play the lyrics behind your desktop icons"; AutomationProperties.SetName(wallButton, prefs.Wallpaper ? "Desktop lyrics, on" : "Desktop lyrics, off");
        }
        void Say(string head, string text, string button, Action run) { noticeTitle.Text = head; noticeText.Text = text; noticeButton.Content = button; noticeButton.Visibility = button == "" ? Visibility.Collapsed : Visibility.Visible; noticeRun = run; }
        void Open() => Import(this, new RoutedEventArgs());
        bool words = cues.Length > 0; notice.Visibility = words && prefs.Show ? Visibility.Collapsed : Visibility.Visible; sample!.Visibility = words && prefs.Show ? Visibility.Visible : Visibility.Hidden;
        if (words && !prefs.Show) Say("Lyrics are hidden", "They stay off every screen until you show them again.", "Show lyrics", () => { prefs.Show = true; Apply(true); });
        else if (title == "") Say("Play something", prefs.Follow == "" ? "Luma follows Spotify, YouTube Music in your browser, and other players on this PC." : $"Luma is following only {NameOf(prefs.Follow)}. Choose another player in the bottom left corner.", "Try a demo", () => PreviewSong(this, new RoutedEventArgs()));
        else if (pending != null || message == "Next song") Say("Finding lyrics…", "", "", () => { });
        else if (!online) Say("Online lyrics are off", "Turn them on to look up this song, or open a lyrics file.", "Turn on", () => SetOnline(true));
        else if (message == NetworkBlocks) Say("Lyrics are blocked here", "This network blocks the lyric sites. Songs you’ve played before still work.", "Open a lyrics file", Open);
        else Say("No lyrics for this song", detail.Contains("timed out") || detail.Contains("unavailable") ? "The lyric sites didn’t answer. You can open a lyrics file instead." : "LRCLIB and NetEase have no timed lyrics for it.", "Open a lyrics file", Open);
        notice.ToolTip = detail == "" ? null : detail;
    }

    // ---- settings parts ----------------------------------------------------------------------------------------
    void Heading(string text, string? sub = null, UIElement? right = null)
    {
        var row = new DockPanel { Margin = new Thickness(2, 0, 2, 20) }; if (right != null) { DockPanel.SetDock(right, Dock.Right); ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Bottom; row.Children.Add(right); }
        var words = new StackPanel(); var head = Headline(text, 32, tone.Text); words.Children.Add(head); if (sub != null) { var l = Label(sub, 15, tone.Sub); l.Margin = new Thickness(0, 3, 0, 0); words.Children.Add(l); }
        row.Children.Add(words); page!.Children.Add(row);
    }
    /// <summary>A rounded group of rows with hairlines between them.</summary>
    StackPanel Group(string? name = null, string? foot = null)
    {
        if (name != null) { var l = Label(name, 13, tone.Sub, true); l.Margin = new Thickness(18, 4, 0, 7); page!.Children.Add(l); }
        var rows = new StackPanel(); page!.Children.Add(new Border { Child = rows, Background = Brush(tone.Card), CornerRadius = Cut(16), Margin = new Thickness(0, 0, 0, foot == null ? 20 : 7) });
        if (foot != null) { var l = Label(foot, 12, tone.Sub); l.Margin = new Thickness(18, 0, 18, 20); page.Children.Add(l); }
        return rows;
    }
    void Entry(StackPanel into, string title, string? sub, UIElement? control, string? glyph = null, string tint = "#5F5F65")
    {
        var grid = new DockPanel { MinHeight = sub == null ? 50 : 60, Margin = new Thickness(18, 0, 18, 0) };
        if (glyph != null) { var chip = new Border { Width = 32, Height = 32, CornerRadius = Cut(9), Background = Brush(Tinted(tint)), Child = Glyph(glyph, 16, "#FFFFFF"), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center }; grid.Children.Add(chip); }
        if (control != null) { DockPanel.SetDock(control, Dock.Right); ((FrameworkElement)control).VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)control).Margin = new Thickness(16, 6, 0, 6); grid.Children.Add(control); }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 0, 8) }; var head = Label(title, 15, tone.Text); head.FontWeight = FontWeights.Medium; words.Children.Add(head);
        if (sub != null) { var l = Label(sub, 13, tone.Sub); l.Margin = new Thickness(0, 2, 0, 0); words.Children.Add(l); }
        grid.Children.Add(words); Under(into, glyph != null ? 64 : 18); into.Children.Add(grid);
    }
    void Under(StackPanel into, double from) { if (into.Children.Count > 0) into.Children.Add(new Border { Height = 1, Background = Brush(tone.Edge), Margin = new Thickness(from, 0, 18, 0) }); }
    void SwitchRow(StackPanel into, string title, string? sub, bool on, Action<bool> set, string? glyph = null, string tint = "", bool rebuild = false) =>
        Entry(into, title, sub, Switch(title, on, x => { set(x); if (rebuild) Gently(260); else Apply(); }), glyph, tint);
    void DialRow(StackPanel into, string title, double value, double min, double max, double step, string unit, Action<double> set, bool rebuild = false)
    {
        var number = Label(value.ToString("0.#") + unit, 14, tone.Sub); number.Width = 58; number.TextAlignment = TextAlignment.Right;
        Entry(into, title, null, Across(10, Dial(title, value, min, max, step, v => { number.Text = v.ToString("0.#") + unit; set(v); Apply(rebuild); }), number));
    }
    Button Quiet(string text, Action run) { var b = Flat(text, run, tone.Fill, tone.Text, 10, 34); b.Padding = new Thickness(14, 0, 14, 0); b.FontSize = 13; return b; }
    void LinkRow(StackPanel into, string text, Action run) { Under(into, 18); var b = Flat(text, run, "#00FFFFFF", tone.Link, 16, 50); b.FontSize = 15; into.Children.Add(b); }
    void ColourRow(StackPanel into, string title, string code, Action<string> set)
    {
        var box = new TextBox { Text = code, Width = 84, MaxLength = 7, Foreground = Brush(tone.Text), CaretBrush = Brush(tone.Text), Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 14 }; AutomationProperties.SetName(box, title + " colour code");
        Button chip = null!; chip = Flat("", () =>
        {
            using var dialog = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.ColorTranslator.FromHtml(code) };
            if (dialog.ShowDialog(new NativeOwner(studio!)) == Forms.DialogResult.OK) box.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        }, code, null, 8, 30); chip.Width = 46; chip.ToolTip = "Choose a colour"; AutomationProperties.SetName(chip, title + " colour");
        box.TextChanged += (_, _) => { if (System.Text.RegularExpressions.Regex.IsMatch(box.Text, "^#[a-fA-F0-9]{6}$")) { code = box.Text; chip.Background = Brush(code); set(code); Apply(); } };
        var ring = new Border { Child = chip, BorderBrush = Brush(tone.Edge), BorderThickness = new Thickness(1), CornerRadius = Cut(9), Padding = new Thickness(0) };
        Entry(into, title, null, Across(10, ring, new Border { Child = box, Background = Brush(tone.Fill), CornerRadius = Cut(8), Height = 32, Padding = new Thickness(9, 0, 4, 0) }));
    }

    // ---- looks -------------------------------------------------------------------------------------------------
    UniformGrid? lookGrid; object? lookTone; readonly List<Action> lookFresh = new();
    static readonly System.Threading.Tasks.Task<string[]> installed = System.Threading.Tasks.Task.Run(() => Fonts.SystemFontFamilies.Select(f => f.Source).ToArray());
    /// <summary>Draws the cards out of sight while nothing else is going on, so the first visit to Looks does not hold up the picture.</summary>
    void WarmLooks(int n = 0)
    {
        if (n >= Looks.Length || studio == null || tab == 1) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            var view = new LyricView { Host = this, Tile = Looks[n].Name }; var size = new Size(290, 168); view.Measure(size); view.Arrange(new Rect(size)); After(120, () => WarmLooks(n + 1));
        });
    }
    void LooksPage()
    {
        string[] moods = ["All", "Calm", "Playful", "Bold", "Retro"];
        Heading("Looks", "Point at one to see it move.", Segments(moods, Array.IndexOf(moods, mood), n => { mood = moods[n]; RefreshStudio(); }));
        // The cards are the costly part of the page, so they are made once and only filtered after that.
        if (lookGrid == null || lookTone != (object)tone) { lookCards.Clear(); lookFresh.Clear(); lookTone = tone; lookGrid = Cards(); }
        page!.Children.Add(lookGrid); foreach (var fresh in lookFresh) fresh();
        MarkLooks();
        var tune = Group();
        DialRow(tune, "Size", prefs.Size, 16, 76, 1, "", v => prefs.Size = v);
        var dots = new StackPanel { Orientation = Orientation.Horizontal }; string[] names = [worn.Classic ? "White" : "From the theme", "Yellow", "Coral", "Sky", "Acid", "Red", "Violet"], codes = ["#FFFFFF", "#F3C64E", "#FF8A6B", "#7CC4FF", "#B8FF2E", "#FF2A3D", "#A56BFF"];
        void Dot(string name, Brush fill, bool on, Action pick)
        {
            var circle = new Border { Width = 24, Height = 24, CornerRadius = Cut(12), Background = fill, BorderBrush = Brush("#30808080"), BorderThickness = new Thickness(1) };
            var b = Flat(new Border { Child = circle, CornerRadius = Cut(16), BorderThickness = new Thickness(2.5), BorderBrush = on ? Brush(Acid) : Brushes.Transparent, Padding = new Thickness(2) }, () => { pick(); Apply(); RefreshStudio(); }, "#00FFFFFF", null, 17, 34); b.Padding = new Thickness(0); b.Margin = new Thickness(2, 0, 0, 0); b.ToolTip = name; AutomationProperties.SetName(b, name + (on ? ", selected" : "")); dots.Children.Add(b);
        }
        Dot("From the album art", art ?? new LinearGradientBrush(Color.FromRgb(242, 166, 90), Color.FromRgb(31, 95, 107), 60), prefs.Auto, () => prefs.Auto = true);
        for (int i = 0; i < codes.Length; i++) { string code = codes[i]; Dot(names[i], Brush(i == 0 && !worn.Classic ? "#" + worn.Lit : code), !prefs.Auto && prefs.Accent == code, () => { prefs.Auto = false; prefs.Accent = code; }); }
        Entry(tune, "Colour of the word being sung", null, dots);
        LinkRow(tune, more ? "Fewer options" : "Font and more", () => { more = !more; RefreshStudio(); });
        if (!more) return;
        var type = Group("Type"); string[] faces = ["Auto", "Inter", "Arial Rounded MT", "Georgia", "Consolas"]; string[] kinds = ["By theme", "Sans", "Rounded", "Serif", "Mono"];
        Entry(type, "Style", null, Segments(kinds, Array.IndexOf(faces, prefs.Font), n => { prefs.Font = faces[n]; Apply(); RefreshStudio(); }, faces.Select((x, i) => i < 2 ? Shape.Sans : new FontFamily(x)).ToArray()));
        var font = new ComboBox { Style = (Style)FindResource("Pick"), ItemsSource = installed.Result.Append(prefs.Font).Append("Inter").Concat(Shape.Own).Distinct().Order().ToArray(), SelectedItem = prefs.Font, FontSize = 14, MaxDropDownHeight = 250, Width = 230, Background = Brush(tone.Fill), Foreground = Brush(tone.Text), BorderBrush = Brush(tone.Card) }; AutomationProperties.SetName(font, "Installed fonts");
        font.SelectionChanged += (_, _) => { if (font.SelectedItem is string value) { prefs.Font = value; Apply(); } }; Entry(type, "Any installed font", null, font);
        SwitchRow(type, "Bold", null, prefs.Bold, b => prefs.Bold = b); SwitchRow(type, "Italic", null, prefs.Italic, b => prefs.Italic = b);
        Entry(type, "Line up", null, Segments(["Left", "Centre", "Right"], prefs.Align, n => { prefs.Align = n; Apply(); RefreshStudio(); }));
        var ink = Group("Colours"); ColourRow(ink, "Lyrics", prefs.Text, v => prefs.Text = v); ColourRow(ink, "Word being sung", prefs.Accent, v => { prefs.Accent = v; prefs.Auto = false; }); ColourRow(ink, "Lines around it", prefs.Secondary, v => prefs.Secondary = v);
        LinkRow(ink, "Reset colours", () => { var d = new Preferences(); (prefs.Auto, prefs.Text, prefs.Accent, prefs.Secondary) = (d.Auto, d.Text, d.Accent, d.Secondary); Apply(); RefreshStudio(); });
        var show = Group("Detail"); SwitchRow(show, "Colour the word being sung", null, prefs.Words, b => prefs.Words = b); SwitchRow(show, "Emoji for some words", "In Fisheye, Warp, Lens, Fishbowl, Tag, Slots, Flash, Moments, Thread and Labels", prefs.Emoji, b => prefs.Emoji = b); SwitchRow(show, "Show the lines around it", "In Lines and Haze", prefs.Context, b => prefs.Context = b); SwitchRow(show, "Dark backing", "Helps on busy pictures and bright windows", prefs.Shadow, b => prefs.Shadow = b);
    }
    UniformGrid Cards()
    {
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(-11, 0, -11, 0) };
        foreach (var look in Looks)
        {
            var view = new LyricView { Host = this, Tile = look.Name, ClipToBounds = true, Margin = Inset(look.Name) };
            var art = new Border { Height = 168, CornerRadius = Cut(17), Background = Wash(look, worn.Classic) }; var figure = Patterns.Shown(); Patterns.Lay(figure, Bare(look.Name) ? "" : look.Pattern, Array.IndexOf(Looks, look), look.Lit, worn.Light && look.Name != "Code"); var both = new Grid(); both.Children.Add(figure); both.Children.Add(view); art.Child = both;
            art.SizeChanged += (_, _) => art.Clip = new RectangleGeometry(new Rect(art.RenderSize), Cut(17).TopLeft, Cut(17).TopLeft);
            var ring = new Border { Child = art, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(3), CornerRadius = Cut(23), Padding = new Thickness(3) };
            var tick = new Border { Width = 22, Height = 22, CornerRadius = Cut(11), Background = Brush(Acid), Child = Glyph("\uE73E", 11, AcidInk), VerticalAlignment = VerticalAlignment.Center };
            var words = new StackPanel(); var name = Label(look.Name, 15, tone.Text, true); if (look.Face is not ("Inter" or "Mono")) { name.FontWeight = FontWeights.Normal; name.FontFamily = Shape.Named(look.Face); name.FontSize = 21 * Shape.Fit(look.Face); } words.Children.Add(name); words.Children.Add(Label(look.Caption, 13, tone.Sub));
            var stack = new StackPanel(); stack.Children.Add(ring); var under = new DockPanel { Margin = new Thickness(8, 7, 8, 0), MinHeight = 40 }; DockPanel.SetDock(tick, Dock.Right); under.Children.Add(tick); under.Children.Add(words); stack.Children.Add(under);
            var card = Flat(stack, () => { prefs.Style = look.Name; Apply(); MarkLooks(); }, "#00FFFFFF", null, 24, double.NaN); card.HorizontalContentAlignment = HorizontalAlignment.Stretch; card.Padding = new Thickness(0, 0, 0, 10); AutomationProperties.SetName(card, look.Name + ". " + look.Caption);
            bool Pinned() => prefs.Pinned.Contains(look.Name); Button pin = null!; pin = Flat(Glyph(Pinned() ? "\uE735" : "\uE734", 14), () => { if (!prefs.Pinned.Remove(look.Name)) prefs.Pinned.Add(look.Name); ((TextBlock)pin.Content).Text = Pinned() ? "\uE735" : "\uE734"; Apply(); }, "#B3FFFFFF", "#1D1D1F", 15, 30);
            pin.Width = 30; pin.Padding = new Thickness(0); pin.HorizontalAlignment = HorizontalAlignment.Right; pin.VerticalAlignment = VerticalAlignment.Top; pin.Margin = new Thickness(0, 15, 15, 0); pin.Opacity = Pinned() ? 1 : 0; pin.ToolTip = "Keep in the tray panel"; AutomationProperties.SetName(pin, "Keep " + look.Name + " in the tray panel");
            var cell = new Grid { Margin = new Thickness(5, 0, 5, 12) }; cell.Children.Add(card); cell.Children.Add(pin); grid.Children.Add(cell);
            pin.GotKeyboardFocus += (_, _) => pin.Opacity = 1; pin.LostKeyboardFocus += (_, _) => pin.Opacity = Pinned() || cell.IsMouseOver ? 1 : 0;
            void Hover(bool on) { if (on) hovered = view; else if (hovered == view) hovered = null; view.Live = on; view.InvalidateVisual(); pin.To(OpacityProperty, on || Pinned() ? 1 : 0, .16); Pace(); }
            cell.MouseEnter += (_, _) => Hover(true); cell.MouseLeave += (_, _) => Hover(false); lookCards.Add((look.Name, ring, tick));
            lookFresh.Add(() =>
            {
                cell.Visibility = mood == "All" || look.Mood == mood ? Visibility.Visible : Visibility.Collapsed; if (view.Live) { view.Live = false; view.InvalidateVisual(); }
                ((TextBlock)pin.Content).Text = Pinned() ? "\uE735" : "\uE734"; pin.BeginAnimation(OpacityProperty, null); pin.Opacity = Pinned() ? 1 : 0;
            });
        }
        return grid;
    }
    void MarkLooks() { foreach (var (name, ring, tick) in lookCards) { bool on = name == prefs.Style; ring.BorderBrush = on ? Brush(Acid) : Brushes.Transparent; tick.To(OpacityProperty, on ? 1 : 0, .2); } }

    // ---- desktop -----------------------------------------------------------------------------------------------
    void DesktopPage()
    {
        Heading("Desktop"); var screens = Forms.Screen.AllScreens; var all = screens.Select(x => x.Bounds).Aggregate(System.Drawing.Rectangle.Union);
        double k = Math.Min(560.0 / all.Width, 150.0 / all.Height); var map = new Canvas { Width = all.Width * k, Height = all.Height * k + 28, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 18) }; page!.Children.Add(map);
        for (int i = 0; i < screens.Length; i++)
        {
            var at = screens[i].Bounds; string id = screens[i].DeviceName; bool on = !prefs.Disabled.Contains(id), lit = on && (prefs.Wallpaper || prefs.Overlay); double w = at.Width * k - 10, h = at.Height * k - 6;
            var text = Label("Keep the music", w / 11.5, lit ? prefs.Text : tone.Sub, true); text.FontWeight = FontWeights.ExtraBold; text.HorizontalAlignment = HorizontalAlignment.Center; text.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            var b = Flat(new Border { Width = w, Height = h, CornerRadius = Cut(9), BorderThickness = new Thickness(4), BorderBrush = Brush(tone == Night ? "#77777D" : "#1D1D1F"), Background = on && prefs.Wallpaper ? Backdrop().Brush : Brush(on ? tone.Fill : tone.Edge), Child = text }, () => { if (!prefs.Disabled.Remove(id)) prefs.Disabled.Add(id); Apply(true); RefreshStudio(); }, "#00FFFFFF", null, 9, h); b.Width = w; b.Padding = new Thickness(0);
            string name = screens[i].Primary ? "Main display" : "Display " + id.Replace(@"\\.\DISPLAY", ""); AutomationProperties.SetName(b, name + (on ? ", on" : ", off")); b.ToolTip = on ? "Click to leave this display out" : "Click to use this display"; Canvas.SetLeft(b, (at.X - all.X) * k + 5); Canvas.SetTop(b, (at.Y - all.Y) * k); map.Children.Add(b);
            if (all.Height > at.Height * 1.5) continue; var l = Label(name + (on ? "" : ", off"), 12, tone.Sub); l.Width = w; l.TextAlignment = TextAlignment.Center; l.TextWrapping = TextWrapping.NoWrap; Canvas.SetLeft(l, (at.X - all.X) * k + 5); Canvas.SetTop(l, (at.Bottom - all.Y) * k + 2); map.Children.Add(l);
        }
        var wall = Group(); SwitchRow(wall, "Wallpaper", wallFailed && prefs.Wallpaper ? "Windows isn’t letting Luma draw behind the icons right now" : "Lyrics play behind your icons", prefs.Wallpaper, x => { prefs.Wallpaper = x; Soon(); }, "\uE7F4", "#1F5F6B", true);
        var choices = new UniformGrid { Rows = 1, Margin = new Thickness(12, 12, 12, 14) }; Under(wall, 64); wall.Children.Add(choices);
        void Back(string name, int n, Brush fill, UIElement? inside = null)
        {
            bool on = prefs.Backdrop == n; var chip = new Border { Height = 56, CornerRadius = Cut(11), Background = fill, Child = inside, BorderBrush = Brush(tone.Edge), BorderThickness = new Thickness(1) };
            var l = Label(name, 13, tone.Text, on); l.HorizontalAlignment = HorizontalAlignment.Center; l.Margin = new Thickness(0, 5, 0, 0); var stack = new StackPanel(); stack.Children.Add(new Border { Child = chip, BorderThickness = new Thickness(2.5), Padding = new Thickness(2), CornerRadius = Cut(15), BorderBrush = on ? Brush(Acid) : Brushes.Transparent }); stack.Children.Add(l);
            var b = Flat(stack, () =>
            {
                if (n == 2)
                {
                    var file = new Microsoft.Win32.OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp" };
                    if (file.ShowDialog(studio) == true) prefs.Picture = file.FileName; else if (prefs.Picture == "") return;
                }
                prefs.Backdrop = n; Apply(); RefreshStudio();
            }, "#00FFFFFF", null, 14, 90); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(3, 2, 3, 2); AutomationProperties.SetName(b, name + " background" + (on ? ", selected" : "")); choices.Children.Add(b);
        }
        Back("Album art", 1, coverScene ?? new LinearGradientBrush(Color.FromRgb(242, 166, 90), Color.FromRgb(31, 95, 107), 90)); Back("Theme", 0, Sky(activeIndex)); Back("Colour", 3, Brush(prefs.Fill));
        var shot = prefs.Backdrop == 2 ? Backdrop().Brush : null; Back("Photo", 2, shot ?? Brush("#8FA9BD"), shot == null ? Glyph("\uEB9F", 20, "#FFFFFF") : null);
        if (prefs.Backdrop == 3) ColourRow(wall, "Background colour", prefs.Fill, v => prefs.Fill = v);
        var over = Group(); SwitchRow(over, "Overlay", "Lyrics float above your apps. Clicks pass through.", prefs.Overlay, x => { prefs.Overlay = x; Soon(); }, "\uE81E", "#6A3FC8", true);
        if (prefs.Overlay) { DialRow(over, "Across", prefs.X, 0, 100, 1, "%", v => prefs.X = v, true); DialRow(over, "Down", prefs.Y, 0, 100, 1, "%", v => prefs.Y = v, true); DialRow(over, "Width", prefs.Width, 20, 100, 1, "%", v => prefs.Width = v, true); }
        Entry(over, "Floating player", "A small window that stays on top", Quiet("Open", () => { returnToPlayer = true; studio?.Close(); }), "\uE8A7", "#C2502E");
        var shut = Group(null, "The lyric lock screen is a view, not a lock. With the last switch on, the first key or mouse movement locks Windows."); Entry(shut, "Lyric lock screen", "A clock and your lyrics, full screen", Quiet("Start now", ShowCurtain), "\uE72E", "#3C3C43");
        SwitchRow(shut, "Start when I’m away and music is playing", null, prefs.IdleStart, x => { prefs.IdleStart = x; Soon(); }); if (prefs.IdleStart) DialRow(shut, "Wait", prefs.IdleMinutes, 1, 60, 1, " min", v => prefs.IdleMinutes = v);
        SwitchRow(shut, "Open it with Ctrl+Alt+L", prefs.LockKey && !keyHeld ? "Another app or your keyboard layout already uses these keys" : null, prefs.LockKey, x => { prefs.LockKey = x; ListenForKeys(); Soon(); });
        SwitchRow(shut, "Lock Windows when I come back", null, prefs.LockAfter, x => prefs.LockAfter = x);
        var when = Group(); SwitchRow(when, "Show lyrics", null, prefs.Show, x => prefs.Show = x, null, "", true); SwitchRow(when, "Hide lyrics while paused", null, prefs.HidePaused, x => prefs.HidePaused = x); SwitchRow(when, "Keep the screen awake with music", null, prefs.Awake, x => prefs.Awake = x);
        LinkRow(Group(null, "Takes the wallpaper and overlay off and shows your own desktop again."), "Reset desktop", ResetDesktop);
    }

    // ---- timing and general ------------------------------------------------------------------------------------
    void TimingPage()
    {
        Heading("Timing", "Move the lyrics if they run early or late."); var g = Group(null, "Later is negative, earlier is positive. The shift goes back to zero with the next song unless you keep it.");
        void Set(double v) { shift = Math.Clamp(Math.Round(v, 1), -10, 10); if (prefs.Remember) prefs.Offset = shift; Apply(); RefreshStudio(); }
        var now = Label((shift > 0 ? "+" : "") + shift.ToString("0.0") + " s", 40, tone.Text, true); now.FontWeight = FontWeights.Bold; now.HorizontalAlignment = HorizontalAlignment.Center; now.Margin = new Thickness(0, 20, 0, 10); g.Children.Add(now);
        var steps = Across(10, Quiet("0.1 s later", () => Set(shift - .1)), Quiet("Reset", () => Set(0)), Quiet("0.1 s earlier", () => Set(shift + .1))); steps.HorizontalAlignment = HorizontalAlignment.Center; steps.Margin = new Thickness(0, 0, 0, 20); g.Children.Add(steps);
        SwitchRow(g, "Keep this shift for every song", null, prefs.Remember, b => { prefs.Remember = b; prefs.Offset = b ? shift : 0; });
        var song = Group("This song", "Some songs only have the time of each line. For those, Luma works out the words.");
        string state = clock.IsRunning ? "The demo" : title == "" ? "Nothing is playing" : cues.Length == 0 ? "No lyrics yet" : local ? "From your file" : cues.Any(x => x.Words != null) ? "Timed word by word" : "Timed line by line";
        Entry(song, title == "" ? "No song" : title, state, null); LinkRow(song, "Open a lyrics file", () => { Import(this, new RoutedEventArgs()); RefreshStudio(); });
    }
    void GeneralPage()
    {
        Heading("General"); int kept = SavedCount();
        var find = Group("Lyrics", "Luma sends the title, artist and length of what is playing, including browser media, to LRCLIB and NetEase. Lyrics it finds stay on this PC, so those songs also work offline or where the sites are blocked.");
        SwitchRow(find, "Find lyrics online", null, online, SetOnline); Entry(find, "Saved on this PC", kept == 1 ? "1 song" : kept + " songs", kept > 0 ? Quiet("Clear", () => { ForgetSaved(); RefreshStudio(); }) : null);
        var move = Group("Animation", "Automatic follows your display, eases off on battery and simplifies the effects on slower PCs."); Entry(move, "Smoothness", null, Segments(["Automatic", "Smoothest", "Save power"], prefs.Smoothness, n => { prefs.Smoothness = n; strain = 0; Settle(); Apply(); RefreshStudio(); }));
        SwitchRow(move, "Animate the lyrics", null, prefs.Motion, b => prefs.Motion = b);
        var small = Group("Floating player"); SwitchRow(small, "Keep it on top", null, prefs.Above, b => prefs.Above = b); DialRow(small, "Background", prefs.Opacity, 0, 100, 1, "%", v => prefs.Opacity = v);
        var fresh = Group("Updates"); SwitchRow(fresh, "Update automatically", updateNote == "" ? null : updateNote, prefs.AutoUpdate, b => prefs.AutoUpdate = b); if (staged != null) LinkRow(fresh, "Restart to update", RestartToUpdate); else if (Released) LinkRow(fresh, "Check now", () => _ = CheckUpdates(true));
        var demo = Group(); LinkRow(demo, clock.IsRunning ? "Stop the demo" : "Play the demo", () => { PreviewSong(this, new RoutedEventArgs()); Go(0); });
        LinkRow(demo, "Reset all settings", () =>
        {
            if (MessageBox.Show(studio!, "Put every setting back to how Luma came? Saved lyrics are kept.", "Luma", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            prefs = new() { Online = online, TrayTold = true }; shift = 0; Apply(true); RefreshStudio();
        });
        saveNotice = Label("", 12, tone.Sub); page!.Children.Add(saveNotice);
    }
    sealed class NativeOwner(Window window) : Forms.IWin32Window { public IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(window).Handle; }

    // ---- pictures for checking ---------------------------------------------------------------------------------
    static void Picture(Visual root, double width, double height, string name)
    {
        var bmp = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32); bmp.Render(root);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using var file = File.Create(name + ".png"); png.Save(file);
    }
    /// <summary>Draws every look, large and small, with the kind of lyrics real songs come with: pauses, single words, other scripts, lines at the same moment.</summary>
    string TestDrawing()
    {
        string[] songs =
        [
            "[00:01]First line of it\n[00:03]\n[00:05]Back again\n[00:07]   \n[00:09]Last one", "[00:00]\n[00:02]\n[00:04]One\n[00:06]", "[00:02]", "[00:02]Oh", "[00:01]Oh\n[00:03]Fire\n[00:05]Oh\n[00:07]I",
            "[00:01]...\n[00:02]♪\n[00:03]?!\n[00:04]- (yeah) -\n[00:05]\"\"", "[00:01]Same\n[00:01]Same\n[00:01]\n[00:01]Same\n[00:05]Same", "[00:01]🔥 love 👩‍👩‍👧 rain\n[00:03]❤️\n[00:05]love love love fire",
            "[00:01]حبيبي يا نور العين\n[00:04]夜に駆ける、君と\n[00:07]사랑해 baby\n[00:09]Über naïve e\u0301",
            "[00:01]" + string.Join(" ", Enumerable.Repeat("everlasting", 40)) + "\n[00:05]" + new string('W', 90) + "\n[00:09]a b c d e f g h i j k l m n o p q r s t u v w x y z", "[00:01]<00:01.0>Word <00:01.5> <00:02.0>by<00:02.5> word\n[00:04]<00:04.0> <00:04.5>\n[00:06]End"
        ];
        double[] times = [0, .5, 1.02, 1.6, 2.5, 3.3, 4.1, 5.2, 6.4, 7.7, 9.3, 14]; var was = (prefs.Style, prefs.Context, prefs.Words, prefs.Motion, prefs.Align, cues, duration, playing); playing = true;
        (LyricView View, Size Size)[] views = [(new() { Host = this, Live = true }, new(290, 168)), (new() { Host = this, Sample = true }, new(900, 420)), (new() { Host = this, Overlay = true }, new(1000, 90)), (new() { Host = this, Wall = true }, new(1536, 432))];
        try
        {
            foreach (var look in Looks) for (int i = 0; i < songs.Length; i++)
            {
                prefs.Style = look.Name; prefs.Context = i % 2 == 0; prefs.Words = i % 3 != 0; prefs.Motion = i % 5 != 4; prefs.Align = i % 3; cues = Parse(songs[i]); duration = i % 4 == 3 ? 0 : 12;
                foreach (var (view, size) in views)
                {
                    if (view.Live) view.Tile = look.Name; view.Measure(size); view.Arrange(new Rect(size));
                    foreach (double at in times) { frozen = at; LyricView.Fault = null; view.Redraw(); if (LyricView.Fault is { } e) return $"{look.Name}, song {i + 1}, {size.Width} wide, at {at}: {e}"; }
                }
            }
            return "";
        }
        finally { (prefs.Style, prefs.Context, prefs.Words, prefs.Motion, prefs.Align, cues, duration, playing) = was; frozen = null; }
    }
    /// <summary>Writes a strip of frames per look, so timing can be checked without a screen recording. Reports the time spent building a frame.</summary>
    void MotionTest(string[] only)
    {
        Wear(); double[] times = [7.6, 8.03, 8.12, 8.3, 8.75, 8.85, 8.95, 9.2, 10.2, 11.9, 12.15, 12.6]; var log = new System.Text.StringBuilder(); var size = new Size(900, 300);
        foreach (var style in Styles.Where(x => only.Length == 0 || only.Contains(x)))
        {
            prefs.Style = style; var view = new LyricView { Host = this, Sample = true, Width = 900, Height = 300, ClipToBounds = true }; view.Measure(size); view.Arrange(new Rect(size)); var strip = new DrawingVisual();
            using (var dc = strip.RenderOpen())
            {
                dc.DrawRectangle(Brush("#0E1418"), null, new Rect(0, 0, 1812, 1230));
                for (int i = 0; i < times.Length; i++)
                {
                    frozen = times[i]; view.InvalidateVisual(); view.UpdateLayout(); var shot = new RenderTargetBitmap(900, 300, 96, 96, PixelFormats.Pbgra32); shot.Render(view);
                    var at = new Rect(i % 3 * 604, i / 3 * 206, 600, 200); dc.DrawRectangle(Sky(activeIndex).Clone(), null, at); dc.DrawImage(shot, at);
                    dc.DrawText(new FormattedText(times[i].ToString("0.00"), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 11, Brushes.White, 1), at.TopLeft + new Vector(4, 3));
                }
            }
            var watch = System.Diagnostics.Stopwatch.StartNew(); double worst = 0; const int frames = 240;
            for (int i = 0; i < frames; i++) { double from = watch.Elapsed.TotalMilliseconds; frozen = 4 + i / 60.0; view.InvalidateVisual(); view.UpdateLayout(); worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds - from); }
            log.AppendLine($"{style,-18} {watch.Elapsed.TotalMilliseconds / frames,6:0.00} ms average {worst,7:0.00} ms worst"); Picture(strip, 1812, 824, "Motion " + style);
        }
        File.WriteAllText("motion.log", log.ToString()); frozen = null; Leave();
    }
    void GalleryTest()
    {
        Glide.On = false; Wear(); Show(); timer.Stop(); OpenShell(); PreviewSong(this, new RoutedEventArgs()); artist = "Luma demo"; frozen = 9.75; seconds = 9.7;
        void Snapshot(string name) { studio!.UpdateLayout(); UpdateSource(); sample?.InvalidateVisual(); studio.UpdateLayout(); Picture(shell!, shell!.ActualWidth, shell.ActualHeight, name); }
        clock.Stop(); Snapshot("Now Playing"); clock.Reset(); cues = []; title = ""; Snapshot("Nothing playing");
        for (int i = 1; i < tabs.Length; i++) { Go(i); Snapshot(tabs[i]); }
        prefs.Overlay = true; more = true; Go(1); studio!.UpdateLayout(); scroll!.ScrollToEnd(); Snapshot("Looks more"); studio.Close(); Leave();
    }
}
