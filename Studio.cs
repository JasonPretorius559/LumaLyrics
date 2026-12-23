using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Luma;

public partial class Player
{
    Window? studio;
    StackPanel? page;
    LyricView? sample;
    TextBlock? saveNotice;
    ScrollViewer? scroll;
    readonly string[] tabs = ["Size", "Font", "Screen", "Aesthetics", "Sync"];
    int tab = -1;
    Button[] nav = [];
    TextBlock Label(string name, double size = 14, string hex = "#F7F1FC", bool bold = false) => new()
    {
        Text = name,
        FontSize = size,
        Foreground = Brush(hex),
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap
    };
    Button Chip(string name, Action run, bool selected = false)
    {
        var b = new Button
        {
            Content = name,
            Style = (Style)FindResource(typeof(Button)),
            Background = Brush(selected ? "#FFBC99" : "#312B3D"),
            Foreground = Brush(selected ? "#261626" : "#F3E8FD"),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(3)
        };
        b.Click += (_, _) => run(); return b;
    }
    void RefreshStudio()
    {
        if (page == null) return;
        UpdateHero(); page.Children.Clear();
        for (int j = 0; j < nav.Length; j++)
        {
            nav[j].Background = j == tab ? Brush("#43FFFFFF") : Brushes.Transparent;
            nav[j].Foreground = Brushes.White;
        }
        pop.Visibility = tab < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (tab < 0) return;
        page.Children.Add(Label(tabs[tab], 19, "#FFF6FA", true));
        void Add(FrameworkElement x) => page.Children.Add(x);
        void Section(string text)
        {
            var heading = Label(text, 14, "#FFBF9D", true); heading.Margin = new Thickness(4, 12, 4, 6); Add(heading);
        }
        void Note(string text) { var l = Label(text, 12, "#C8BED6"); l.Margin = new Thickness(4, 5, 6, 5); Add(l); }
        void Toggle(string text, bool initial, Action<bool> set, bool rebuild = false)
        {
            var button = Chip("", () => { set(!initial); Apply(rebuild); RefreshStudio(); });
            button.Background = Brushes.Transparent; button.Padding = new Thickness(0, 5, 0, 5);
            var strip = new DockPanel { Width = 294 };
            var state = new Border { CornerRadius = new CornerRadius(15), Width = 42, Height = 23, Background = Brush(initial ? "#F22E60" : "#585361"), Child = new System.Windows.Shapes.Ellipse { Width = 17, Height = 17, Margin = new Thickness(3), Fill = Brushes.White, HorizontalAlignment = initial ? HorizontalAlignment.Right : HorizontalAlignment.Left } };
            DockPanel.SetDock(state, Dock.Right); strip.Children.Add(state); var caption = Label(text, 14); caption.Margin = new Thickness(0, 0, 9, 0); strip.Children.Add(caption); button.Content = strip;
            Add(button);
        }
        void Range(string name, double value, double min, double max, double step, string unit, Action<double> set, bool rebuild = false)
        {
            var row = new DockPanel { Margin = new Thickness(4, 9, 5, 9) };
            var label = Label(name, 13); label.Width = 96; DockPanel.SetDock(label, Dock.Left); row.Children.Add(label);
            var number = Label(value.ToString("0.#") + unit, 13, "#FFCCAE", true); number.Width = 51; number.TextAlignment = TextAlignment.Right; DockPanel.SetDock(number, Dock.Right); row.Children.Add(number);
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 5, VerticalAlignment = VerticalAlignment.Center };
            slider.ValueChanged += (_, _) => { double v = Math.Round(slider.Value, 1); number.Text = v.ToString("0.#") + unit; set(v); Apply(rebuild); };
            row.Children.Add(slider); Add(row);
        }
        void Choices(string[] names, int current, Action<int> set)
        {
            var grid = new UniformGrid { Columns = 3 };
            for (int i = 0; i < names.Length; i++)
            {
                int n = i; var item = Chip(names[i], () => { set(n); Apply(); RefreshStudio(); }, n == current); item.Padding = new Thickness(3, 8, 3, 8); grid.Children.Add(item);
            }
            Add(grid);
        }
        if (tab == 0)
        {
            Range("Lyric size", prefs.Size, 16, 76, 1, " px", v => prefs.Size = v);
            Choices(["Left", "Centre", "Right"], prefs.Align, v => prefs.Align = v);
            Section("Overlay position");
            Range("Horizontal", prefs.X, 0, 100, 1, "%", v => prefs.X = v, true);
            Range("Vertical", prefs.Y, 0, 100, 1, "%", v => prefs.Y = v, true);
            Range("Width", prefs.Width, 20, 100, 1, "%", v => prefs.Width = v, true);
            Note("Enable the desktop overlay in Screen to position lyrics over other apps.");
        }
        else if (tab == 1)
        {
            Section("Typography");
            string[] names = ["Segoe UI", "Arial Rounded MT", "Century Gothic", "Georgia", "Bodoni MT", "Consolas"];
            Choices(["Sans", "Rounded", "Geometric", "Serif", "Display", "Mono"], Array.IndexOf(names, prefs.Font), n => prefs.Font = names[n]);
            var font = new ComboBox { ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Append(prefs.Font).Distinct().Order().ToArray(), SelectedItem = prefs.Font, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(3, 6, 3, 2), FontSize = 14, MaxDropDownHeight = 250 };
            font.SelectionChanged += (_, _) => { if (font.SelectedItem is string value) { prefs.Font = value; Apply(); } };
            Add(font);

            Toggle("Bold", prefs.Bold, b => prefs.Bold = b);
            Toggle("Italic", prefs.Italic, b => prefs.Italic = b);
        }
        else if (tab == 3)
        {
            Section("Colour palette");
            Toggle("Match the highlight to album artwork", prefs.Auto, b => prefs.Auto = b);
            void Swatch(string text, string code, Action<string> set)
            {
                var line = new DockPanel { Margin = new Thickness(4, 4, 4, 4) };
                var box = new TextBox { Text = code, Width = 98, Foreground = Brushes.White, Background = Brush("#302C3D"), BorderThickness = new Thickness(0), Padding = new Thickness(9, 7, 9, 7), MaxLength = 7, VerticalContentAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(box, Dock.Right); line.Children.Add(box);
                var chip = Chip(" ", () =>
                {
                    using var dialog = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.ColorTranslator.FromHtml(code) };
                    if (dialog.ShowDialog(new NativeOwner(studio!)) == Forms.DialogResult.OK)
                    {
                        set($"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}"); Apply(); RefreshStudio();
                    }
                });
                chip.Background = Brush(code); chip.Width = 65; chip.ToolTip = "Choose a colour"; DockPanel.SetDock(chip, Dock.Right);
                box.TextChanged += (_, _) =>
                {
                    if (System.Text.RegularExpressions.Regex.IsMatch(box.Text, "^#[a-fA-F0-9]{6}$"))
                    {
                        code = box.Text; set(code); chip.Background = Brush(code); Apply();
                    }
                };
                line.Children.Add(chip); line.Children.Add(Label(text)); Add(line);
            }
            Swatch("Lyric text", prefs.Text, v => prefs.Text = v);
            Swatch("Highlight", prefs.Accent, v => { prefs.Accent = v; });
            Swatch("Secondary text", prefs.Secondary, v => prefs.Secondary = v);
            Add(Chip("Reset colours", () => { var d = new Preferences(); prefs.Auto = false; prefs.Text = d.Text; prefs.Accent = d.Accent; prefs.Secondary = d.Secondary; RefreshStudio(); Apply(); }));
            Section("Floating player");
            Toggle("Floating player on top", prefs.Above, b => prefs.Above = b);
            Toggle("Floating player illustration", prefs.Scene, b => prefs.Scene = b);
            Toggle("Dark backing behind lyrics", prefs.Shadow, b => prefs.Shadow = b);
            Range("Panel opacity", prefs.Opacity, 0, 100, 1, "%", v => prefs.Opacity = v);
        }
        else if (tab == 2)
        {

            Toggle("Show lyrics", prefs.Show, b => prefs.Show = b, true);
            Toggle("Keep screen awake with music", prefs.Awake, b => prefs.Awake = b);
            Section("Show on");
            Toggle("Enable click-through lyrics", prefs.Overlay, b => prefs.Overlay = b, true);

            foreach (var screen in Forms.Screen.AllScreens)
            {
                var id = screen.DeviceName;
                Toggle($"{id.Replace(@"\\.\", "")}    ·    {screen.Bounds.Width} × {screen.Bounds.Height}" + (screen.Primary ? "    ·    Main" : ""), !prefs.Disabled.Contains(id), b => { if (b) prefs.Disabled.Remove(id); else prefs.Disabled.Add(id); }, true);
            }

            Toggle("Hide lyrics while paused", prefs.HidePaused, b => prefs.HidePaused = b);
            Note("Minimize Luma to leave only the overlay.");

        }
        else
        {
            Section("Custom sync");
            Range("Timing shift", shift, -10, 10, .1, " s", v => { shift = v; if (prefs.Remember) prefs.Offset = v; });
            var actions = new UniformGrid { Columns = 3 };
            void Step(string label, double delta) => actions.Children.Add(Chip(label, () =>
            {
                shift = delta == 0 ? 0 : Math.Clamp(Math.Round(shift + delta, 1), -10, 10);
                if (prefs.Remember) prefs.Offset = shift; Apply(); RefreshStudio();
            }));
            Step("0.1 s later", -.1); Step("Reset sync", 0); Step("0.1 s earlier", .1); Add(actions);
            Toggle("Keep this shift for every song", prefs.Remember, b => { prefs.Remember = b; prefs.Offset = b ? shift : 0; });
            Section("Playback");
            Toggle("Highlight the current word in line styles", prefs.Words, b => prefs.Words = b);
            Toggle("Show surrounding lines in Classic and Silk", prefs.Context, b => prefs.Context = b);
            Toggle("Animate transitions and moving scenes", prefs.Motion, b => prefs.Motion = b);
            Note("Word timing uses supplied timestamps when available. For line-only lyrics Luma estimates each word’s timing. Positive shifts bring the lyrics forward.");
        }
        if (tab == 3) Add(Chip("Reset all settings", () =>
        {
            if (MessageBox.Show(studio!, "Restore all style, screen and timing settings?", "Luma", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            prefs = new(); shift = 0; Apply(true); RefreshStudio();
        }));
        sample?.InvalidateVisual();
    }
    sealed class NativeOwner(Window window) : Forms.IWin32Window
    {
        public IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(window).Handle;
    }
    void GalleryTest()
    {
        Show(); timer.Stop(); Options(this, new RoutedEventArgs());
        void Snapshot(string name)
        {
            var root = (FrameworkElement)studio!.Content; studio.UpdateLayout(); sample!.InvalidateVisual(); studio.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var file = File.Create(name + ".png"); png.Save(file);
        }
        prefs.Style = "Fisheye"; RefreshStudio(); Snapshot("Studio");
        prefs.Style = "Classic"; RefreshStudio(); Snapshot("Classic");
        foreach (var s in Styles) { prefs.Style = s; Apply(); studio!.UpdateLayout(); var bmp = new RenderTargetBitmap(600, 160, 96, 96, PixelFormats.Pbgra32); bmp.Render(sample!); }
        prefs.Style = "Fisheye";
        for (tab = 0; tab < 5; tab++) { RefreshStudio(); Snapshot("Panel" + tab); }
        tab = 0;
        studio!.Close(); Close();
    }
}
