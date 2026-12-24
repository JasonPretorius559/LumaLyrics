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
            Background = Brush(selected ? "#FFFFFF" : "#1CFFFFFF"),
            Foreground = Brush(selected ? "#0B0A0D" : "#F4F4F5"),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(3)
        };
        b.Click += (_, _) => run(); return b;
    }
    void RefreshStudio()
    {
        if (page == null) return;
        UpdateHero(); MarkTab();
        ShowPanel(tab >= 0);
        if (tab < 0) return;
        page.Children.Clear();
        var name = Label(tabs[tab], 22, "#FFFFFF", true); name.FontFamily = new FontFamily(Shape.Display); name.Margin = new Thickness(4, 2, 4, 6); page.Children.Add(name);
        void Add(FrameworkElement x) => page.Children.Add(x);
        void Section(string text)
        {
            var heading = Label(text, 13, "#8B8B93", true); heading.Margin = new Thickness(4, 16, 4, 6); Add(heading);
        }
        void Note(string text) { var l = Label(text, 12, "#8B8B93"); l.Margin = new Thickness(4, 5, 6, 5); Add(l); }
        void Toggle(string text, bool initial, Action<bool> set, bool rebuild = false)
        {
            bool on = initial;
            var slot = new TranslateTransform(on ? 18 : 0, 0);
            var lit = new Border { CornerRadius = new CornerRadius(12), Background = Brush("#FFAC82"), Opacity = on ? 1 : 0 };
            var knob = new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Margin = new Thickness(3), Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = slot };
            var state = new Grid { Width = 42, Height = 24, VerticalAlignment = VerticalAlignment.Center };
            state.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Brush("#38FFFFFF") }); state.Children.Add(lit); state.Children.Add(knob);
            var button = Chip("", () =>
            {
                on = !on; set(on);
                slot.To(TranslateTransform.XProperty, on ? 18 : 0, .34, null, Glide.Pop); lit.To(UIElement.OpacityProperty, on ? 1 : 0, .22);
                Apply(rebuild);
            });
            button.Background = Brushes.Transparent; button.Padding = new Thickness(6, 7, 6, 7); button.Margin = new Thickness(-2, 1, 0, 1);
            System.Windows.Automation.AutomationProperties.SetName(button, text);
            var strip = new DockPanel { Width = 300 };
            DockPanel.SetDock(state, Dock.Right); strip.Children.Add(state); var caption = Label(text, 14); caption.Margin = new Thickness(0, 0, 9, 0); strip.Children.Add(caption); button.Content = strip;
            Add(button);
        }
        void Range(string name, double value, double min, double max, double step, string unit, Action<double> set, bool rebuild = false)
        {
            var row = new DockPanel { Margin = new Thickness(4, 9, 5, 9) };
            var label = Label(name, 13); label.Width = 96; DockPanel.SetDock(label, Dock.Left); row.Children.Add(label);
            var number = Label(value.ToString("0.#") + unit, 13, "#FFFFFF", true); number.Width = 51; number.TextAlignment = TextAlignment.Right; DockPanel.SetDock(number, Dock.Right); row.Children.Add(number);
            var slider = new Slider { Style = (Style)FindResource("Slide"), Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 5, VerticalAlignment = VerticalAlignment.Center };
            slider.ValueChanged += (_, _) => { double v = Math.Round(slider.Value, 1); number.Text = v.ToString("0.#") + unit; set(v); Apply(rebuild); };
            row.Children.Add(slider); Add(row);
        }
        void Choices(string[] names, int current, Action<int> set, string[]? faces = null)
        {
            var grid = new UniformGrid { Columns = names.Length == 4 ? 4 : 3 };
            for (int i = 0; i < names.Length; i++)
            {
                int n = i; var item = Chip(names[i], () => { set(n); Apply(); RefreshStudio(); }, n == current); item.Padding = new Thickness(3, 10, 3, 10); if (faces != null) { item.FontFamily = new FontFamily(faces[i] == "Segoe UI" ? Shape.Display : faces[i]); item.FontSize = 15; } grid.Children.Add(item);
            }
            Add(grid);
        }
        void Swatch(string text, string code, Action<string> set)
        {
            var line = new DockPanel { Margin = new Thickness(4, 4, 4, 4) };
            var box = new TextBox { Text = code, Width = 98, Foreground = Brushes.White, Background = Brush("#1CFFFFFF"), CaretBrush = Brushes.White, BorderThickness = new Thickness(0), Padding = new Thickness(9, 7, 9, 7), MaxLength = 7, VerticalContentAlignment = VerticalAlignment.Center };
            box.Background = Brushes.Transparent; var field = new Border { Child = box, Background = Brush("#1CFFFFFF"), CornerRadius = new CornerRadius(14), Padding = new Thickness(5, 2, 0, 2) }; DockPanel.SetDock(field, Dock.Right); line.Children.Add(field);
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
            Choices(["Sans", "Rounded", "Geometric", "Serif", "Display", "Mono"], Array.IndexOf(names, prefs.Font), n => prefs.Font = names[n], names);
            var font = new ComboBox { Style = (Style)FindResource("Pick"), ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Append(prefs.Font).Distinct().Order().ToArray(), SelectedItem = prefs.Font, Margin = new Thickness(3, 6, 3, 8), FontSize = 14, MaxDropDownHeight = 250 };
            font.SelectionChanged += (_, _) => { if (font.SelectedItem is string value) { prefs.Font = value; Apply(); } };
            Add(font);

            Toggle("Bold", prefs.Bold, b => prefs.Bold = b);
            Toggle("Italic", prefs.Italic, b => prefs.Italic = b);
        }
        else if (tab == 3)
        {
            Section("Colour palette");
            Toggle("Match the highlight to album artwork", prefs.Auto, b => prefs.Auto = b);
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
            Section("Wallpaper");
            Toggle("Play lyrics behind the desktop icons", prefs.Wallpaper, b => prefs.Wallpaper = b, true);
            Note("Backdrop for the wallpaper and lock screen");
            Choices(["Style", "Album art", "Picture", "Colour"], prefs.Backdrop, n =>
            {
                if (n == 2)
                {
                    var file = new Microsoft.Win32.OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp" };
                    if (file.ShowDialog(studio) == true) prefs.Picture = file.FileName; else if (prefs.Picture == "") return;
                }
                prefs.Backdrop = n;
            });
            if (prefs.Backdrop == 3) Swatch("Background", prefs.Fill, v => prefs.Fill = v);
            Add(Chip("Reset desktop", ResetDesktop));
            Note("Turns off the wallpaper and overlay and shows your own desktop again.");
            Section("Lyric lock screen");
            Add(Chip("Start now", ShowCurtain));
            Toggle("Lock Windows when I come back", prefs.LockAfter, b => prefs.LockAfter = b);
            Toggle("Start when idle with music playing", prefs.IdleStart, b => prefs.IdleStart = b);
            Range("Idle time", prefs.IdleMinutes, 1, 60, 1, " min", v => prefs.IdleMinutes = v);
            Note("A full-screen clock and lyrics view. Your PC is not locked while it is showing. With the switch on, the first key or mouse movement locks Windows.");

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
            Note("Smoothness");
            Choices(["Automatic", "Smoothest", "Save power"], prefs.Smoothness, n => { prefs.Smoothness = n; strain = 0; Settle(); });
            Note("Automatic follows your display's refresh rate, eases off on battery, and simplifies the effects on slower PCs.");
            Note("Word timing uses supplied timestamps when available. For line-only lyrics Luma estimates each word’s timing. Positive shifts bring the lyrics forward.");
            Section("Lyrics");
            Toggle("Find lyrics online", online, SetOnline);
            int kept = SavedCount();
            Note("Sends the title, artist and length of what is playing, including browser media, to LRCLIB and NetEase. Lyrics that are found stay on this PC, so those songs also work offline or where the sites are blocked." + (kept > 0 ? $" Saved so far: {kept}." : ""));
            if (kept > 0) Add(Chip("Clear saved lyrics", () => { ForgetSaved(); RefreshStudio(); }));
            Section("Updates");
            Toggle("Update Luma automatically", prefs.AutoUpdate, b => prefs.AutoUpdate = b);
            Note(updateNote);
            if (staged != null) Add(Chip("Restart to update", RestartToUpdate)); else if (Released) Add(Chip("Check now", () => _ = CheckUpdates(true)));
        }
        if (tab == 3) Add(Chip("Reset all settings", () =>
        {
            if (MessageBox.Show(studio!, "Restore all style, screen and timing settings?", "Luma", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            prefs = new() { Online = online }; shift = 0; Apply(true); RefreshStudio();
        }));
        sample?.InvalidateVisual();
    }
    sealed class NativeOwner(Window window) : Forms.IWin32Window
    {
        public IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(window).Handle;
    }
    /// <summary>Writes a strip of frames per style, so timing can be checked without a screen recording. Reports the time spent building a frame.</summary>
    void MotionTest(string[] only)
    {
        double[] times = [7.6, 8.03, 8.12, 8.3, 8.75, 8.85, 8.95, 9.2, 10.2, 11.9, 12.15, 12.6];
        var log = new System.Text.StringBuilder();
        foreach (var style in Styles.Where(x => only.Length == 0 || only.Contains(x)))
        {
            prefs.Style = style;
            var view = new LyricView { Host = this, Sample = true, Width = 900, Height = 300, ClipToBounds = true };
            var size = new Size(900, 300); view.Measure(size); view.Arrange(new Rect(size));
            var strip = new DrawingVisual();
            using (var dc = strip.RenderOpen())
            {
                dc.DrawRectangle(Brush("#120E18"), null, new Rect(0, 0, 1812, 1230));
                for (int i = 0; i < times.Length; i++)
                {
                    frozen = times[i]; view.InvalidateVisual(); view.UpdateLayout();
                    var shot = new RenderTargetBitmap(900, 300, 96, 96, PixelFormats.Pbgra32); shot.Render(view);
                    var at = new Rect(i % 3 * 604, i / 3 * 206, 600, 200);
                    dc.DrawRectangle(Brush("#0A080D"), null, at); dc.DrawImage(shot, at);
                    dc.DrawText(new FormattedText(times[i].ToString("0.00"), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 11, Brushes.Gray, 1), at.TopLeft + new Vector(4, 3));
                }
            }
            var watch = System.Diagnostics.Stopwatch.StartNew(); double worst = 0; const int frames = 240;
            for (int i = 0; i < frames; i++) { double from = watch.Elapsed.TotalMilliseconds; frozen = 4 + i / 60.0; view.InvalidateVisual(); view.UpdateLayout(); worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds - from); }
            log.AppendLine($"{style,-18} {watch.Elapsed.TotalMilliseconds / frames,6:0.00} ms average {worst,7:0.00} ms worst");
            var bmp = new RenderTargetBitmap(1812, 824, 96, 96, PixelFormats.Pbgra32); bmp.Render(strip);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var file = File.Create("Motion " + style + ".png"); png.Save(file);
        }
        File.WriteAllText("motion.log", log.ToString()); frozen = null; Close();
    }
    void GalleryTest()
    {
        Glide.On = false; Show(); timer.Stop(); Options(this, new RoutedEventArgs());
        void Snapshot(string name)
        {
            frozen = 10.6; headline.Finish();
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
