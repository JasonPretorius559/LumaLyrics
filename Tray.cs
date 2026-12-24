using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Luma;

/// <summary>The panel that opens from the icon by the clock.</summary>
public partial class Player
{
    Window? panel; DateTime panelClosed; TextBlock? panelSong, panelBy; Border? panelArt;
    void TogglePanel()
    {
        // Clicking the icon first takes the focus away, which has already closed the panel.
        if (panel != null) { panel.Close(); return; }
        if ((DateTime.UtcNow - panelClosed).TotalMilliseconds < 300) return;
        var body = new StackPanel();
        panel = new Window
        {
            Title = "Luma panel", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize, Width = 344, SizeToContent = SizeToContent.Height, FontFamily = Shape.Sans, UseLayoutRounding = true, Left = -20000, Top = -20000,
            Content = new Border { Child = body, Margin = new Thickness(8), Padding = new Thickness(13), CornerRadius = new CornerRadius(27), Background = Brush("#F0142A33"), BorderBrush = Brush("#33FFFFFF"), BorderThickness = new Thickness(1) }
        };
        FillPanel(body);
        panel.Deactivated += (_, _) => panel?.Close(); panel.KeyDown += (_, e) => { if (e.Key == Key.Escape) panel?.Close(); };
        panel.Closing += (_, _) => { var p = panel; panel = null; panelClosed = DateTime.UtcNow; panelSong = panelBy = null; panelArt = null; };
        var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea; panel.Show();
        for (int pass = 0; pass < 2; pass++)
        {
            double k = VisualTreeHelper.GetDpi(panel).DpiScaleX; int w = (int)(panel.ActualWidth * k), h = (int)(panel.ActualHeight * k);
            SetWindowPos(new WindowInteropHelper(panel).Handle, IntPtr.Zero, area.Right - w - 4, area.Bottom - h - 4, 0, 0, 0x15);
        }
        panel.Activate(); var rise = new TranslateTransform(); body.RenderTransform = rise; panel.To(OpacityProperty, 1, .16, 0); rise.To(TranslateTransform.YProperty, 0, .32, 12);
    }
    void FillPanel(StackPanel body)
    {
        var was = tone; tone = Glassy; body.Children.Clear();
        panelArt = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(12), Child = Glyph("\uE8D6", 18, "#FFFFFF") }; panelSong = Label("", 15, "#FFFFFF", true); panelBy = Label("", 13, "#D9FFFFFF");
        foreach (var x in new[] { panelSong, panelBy }) { x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; x.MaxWidth = 226; x.HorizontalAlignment = HorizontalAlignment.Left; }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(panelSong); words.Children.Add(panelBy); var head = Across(12, panelArt, words); head.Margin = new Thickness(3, 2, 0, 12); body.Children.Add(head); UpdatePanel();
        void Again() { if (panel != null) FillPanel(body); RefreshStudio(); }
        var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 0) }; body.Children.Add(tiles); int used = Forms.Screen.AllScreens.Count(x => !prefs.Disabled.Contains(x.DeviceName));
        void Tile(string code, string name, string state, bool on, Action run)
        {
            string ink = on ? "#12323C" : "#FFFFFF"; var text = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom }; text.Children.Add(Label(name, 13, ink, true)); text.Children.Add(Label(state, 12, on ? "#3D5A63" : "#D9FFFFFF")); var icon = Glyph(code, 19, ink); icon.HorizontalAlignment = HorizontalAlignment.Left; icon.VerticalAlignment = VerticalAlignment.Top;
            var g = new Grid { Height = 64 }; g.Children.Add(icon); g.Children.Add(text); var b = Flat(g, run, on ? "#FFFFFF" : "#26FFFFFF", ink, 18, 88); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(13, 0, 13, 0); b.Margin = new Thickness(4); AutomationProperties.SetName(b, name + ", " + state); tiles.Children.Add(b);
        }
        Tile("\uE7F4", "Wallpaper", prefs.Wallpaper ? used == 1 ? "1 display" : used + " displays" : "Off", prefs.Wallpaper, () => { prefs.Wallpaper = !prefs.Wallpaper; Apply(true); Again(); });
        Tile("\uE81E", "Overlay", prefs.Overlay ? "On" : "Off", prefs.Overlay, () => { prefs.Overlay = !prefs.Overlay; Apply(true); Again(); });
        Tile("\uE72E", "Lock screen", "Start now", false, () => { panel?.Close(); ShowCurtain(); });
        Tile("\uE8D2", "Look", prefs.Style, false, () => { panel?.Close(); OpenShell(1); });
        var pins = new WrapPanel { Margin = new Thickness(-3, 5, -3, 3) };
        foreach (var name in Styles.Where(prefs.Pinned.Contains)) { bool on = name == prefs.Style; var b = Flat(name, () => { prefs.Style = name; Apply(true); Again(); }, on ? "#FFFFFF" : "#26FFFFFF", on ? "#12323C" : "#FFFFFF", 15, 30); b.FontSize = 13; b.Padding = new Thickness(12, 0, 12, 0); b.Margin = new Thickness(3); pins.Children.Add(b); }
        if (pins.Children.Count > 0) body.Children.Add(pins);
        Button Wide(string text, Action run) { var b = Flat(text, () => { panel?.Close(); run(); }, "#26FFFFFF", "#FFFFFF", 14, 44); b.Margin = new Thickness(0, 5, 0, 0); return b; }
        if (staged != null) body.Children.Add(Wide($"Restart to update to {staged.Version}", RestartToUpdate));
        body.Children.Add(Wide("Open Luma", OpenLuma));
        Button Small(string code, string text, Action run) { var b = Flat(Across(8, Glyph(code, 15, "#FFFFFF"), Label(text, 13)), () => { panel?.Close(); run(); }, "#00FFFFFF", "#FFFFFF", 11, 40); b.Padding = new Thickness(9, 0, 9, 0); AutomationProperties.SetName(b, text); return b; }
        var foot = new DockPanel { Margin = new Thickness(0, 5, 0, -4), LastChildFill = false }; var exit = Small("\uE7E8", "Exit Luma", Leave); DockPanel.SetDock(exit, Dock.Right); foot.Children.Add(exit); foot.Children.Add(Small("\uE7A7", "Reset desktop", ResetDesktop)); body.Children.Add(foot);
        tone = was;
    }
    void UpdatePanel()
    {
        if (panelSong == null) return;
        panelSong.Text = title == "" ? "Nothing playing" : title; panelBy!.Text = title == "" ? "Open Spotify to begin" : artist == "" ? "Now playing" : artist;
        panelArt!.Background = Cover.Background ?? Brush("#2EFFFFFF"); panelArt.Child.Visibility = Cover.Background == null ? Visibility.Visible : Visibility.Hidden;
    }
}
