using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Windows.Media.Control;

namespace Luma;

/// <summary>Which player Luma follows, and the button in the corner of the window that chooses it.</summary>
public partial class Player
{
    const string YouTubeMusic = "YouTube Music";
    /// <summary>Whether a player that Windows knows is the one chosen. A tab in the background can't be told from any other, so YouTube Music stands for whatever a browser plays.</summary>
    static bool Follows(string chosen, string id) => chosen switch { "" => true, "Spotify" => IsSpotify(id), YouTubeMusic => IsBrowser(id), _ => id == chosen };
    /// <summary>The player whose song is showing, also while Windows is between two answers about it.</summary>
    string? PlayerId => watched?.SourceAppUserModelId ?? (title != "" && titledBy != "" ? titledBy : null);
    string PlayerName => PlayerId is not { } id ? prefs.Follow == "" ? "Automatic" : NameOf(prefs.Follow) : youTubeMusicIn == id || prefs.Follow == YouTubeMusic ? YouTubeMusic : NameOf(id);
    string PlayHint => prefs.Follow == "" ? "Open Spotify or YouTube Music" : "Press play in " + NameOf(prefs.Follow);

    static readonly Dictionary<string, (string Name, ImageSource? Icon)> apps = new();
    static string NameOf(string id) => IsSpotify(id) ? "Spotify" : id == YouTubeMusic || IsYouTubeMusic(id) ? YouTubeMusic : AppOf(id).Name;
    static (string Name, ImageSource? Icon) AppOf(string id) { if (!apps.TryGetValue(id, out var x)) apps[id] = x = FindApp(id); return x; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IItemImage { [PreserveSig] int GetImage(System.Drawing.Size size, int flags, out IntPtr bitmap); }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IItem { void BindToHandler(IntPtr a, in Guid b, in Guid c, out IntPtr d); void GetParent(out IntPtr a); [PreserveSig] int GetDisplayName(int kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr context, in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    /// <summary>The name and icon an app has in the Start menu, or those of its running program.</summary>
    static (string, ImageSource?) FindApp(string id)
    {
        string plain = id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? System.IO.Path.GetFileNameWithoutExtension(id) : id;
        try
        {
            if (SHCreateItemFromParsingName("shell:AppsFolder\\" + id, IntPtr.Zero, new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), out var item) >= 0 && item != null)
            {
                string name = ((IItem)item).GetDisplayName(0, out var said) >= 0 && !string.IsNullOrWhiteSpace(said) ? said : plain; ImageSource? icon = null;
                if (((IItemImage)item).GetImage(new(64, 64), 4, out var bitmap) >= 0) try { icon = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); icon.Freeze(); } finally { DeleteObject(bitmap); }
                return (name, icon);
            }
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(plain)) using (p)
                if (p.MainModule?.FileName is { } file && System.Drawing.Icon.ExtractAssociatedIcon(file) is { } own) using (own) { var icon = Imaging.CreateBitmapSourceFromHIcon(own.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); icon.Freeze(); return (p.MainModule.FileVersionInfo.FileDescription is { Length: > 0 } called ? called : plain, icon); }
        }
        catch (Exception) { /* It is still listed, under its own name with a plain icon. */ }
        return (IsBrowser(id) ? "Your browser" : plain.Length is 0 or > 28 ? "Another player" : plain, null);
    }

    static readonly Geometry SpotifyMark = Marked("M12 0C5.4 0 0 5.4 0 12s5.4 12 12 12 12-5.4 12-12S18.66 0 12 0zm5.521 17.34c-.24.359-.66.48-1.021.24-2.82-1.74-6.36-2.101-10.561-1.141-.418.122-.779-.179-.899-.539-.12-.421.18-.78.54-.9 4.56-1.021 8.52-.6 11.64 1.32.42.18.479.659.301 1.02zm1.44-3.3c-.301.42-.841.6-1.262.3-3.239-1.98-8.159-2.58-11.939-1.38-.479.12-1.02-.12-1.14-.6-.12-.48.12-1.021.6-1.141C9.6 9.9 15 10.561 18.72 12.84c.361.181.54.78.241 1.2zm.12-3.36C15.24 8.4 8.82 8.16 5.16 9.301c-.6.179-1.2-.181-1.38-.721-.18-.601.18-1.2.72-1.381 4.26-1.26 11.28-1.02 15.721 1.621.539.3.719 1.02.419 1.56-.299.421-1.02.599-1.559.3z");
    static readonly Geometry YouTubeMusicMark = Marked("M12 0C5.376 0 0 5.376 0 12s5.376 12 12 12 12-5.376 12-12S18.624 0 12 0zm0 19.104c-3.924 0-7.104-3.18-7.104-7.104S8.076 4.896 12 4.896s7.104 3.18 7.104 7.104-3.18 7.104-7.104 7.104zm0-13.332c-3.432 0-6.228 2.796-6.228 6.228S8.568 18.228 12 18.228s6.228-2.796 6.228-6.228S15.432 5.772 12 5.772zM9.684 15.54V8.46L15.816 12l-6.132 3.54z");
    static Geometry Marked(string path) { var x = Geometry.Parse(path); x.Freeze(); return x; }
    /// <summary>The icon of a player at any size. Spotify and YouTube Music are drawn, so they show even where neither is installed.</summary>
    FrameworkElement Badge(string id, double size, string ink)
    {
        if (id == "") return Glyph("\uE8D6", size * .8, ink);
        bool spotify = IsSpotify(id), music = id == YouTubeMusic || IsYouTubeMusic(id);
        if (!spotify && !music) return AppOf(id).Icon is { } icon ? Smooth(new Image { Source = icon, Width = size, Height = size }) : Glyph("\uE8D6", size * .8, ink);
        var mark = new Grid { Width = 24, Height = 24 };
        mark.Children.Add(new Ellipse { Fill = Brush(spotify ? "#121212" : "#FFFFFF"), Margin = new Thickness(1) }); mark.Children.Add(new Path { Data = spotify ? SpotifyMark : YouTubeMusicMark, Fill = Brush(spotify ? "#1ED760" : "#FF0000") });
        return new Viewbox { Child = mark, Width = size, Height = size };
        static Image Smooth(Image x) { RenderOptions.SetBitmapScalingMode(x, BitmapScalingMode.HighQuality); return x; }
    }

    // ---- the button and its menu -------------------------------------------------------------------------------
    Button? playerButton; Border playerIcon = null!; TextBlock playerName = null!, playerState = null!; UIElement playerText = null!; Popup? playerMenu; string playerShown = "";
    Button PlayerButton()
    {
        playerShown = ""; playerIcon = new Border { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center };
        playerName = Label("", 13, tone.Text, true); playerState = Label("", 11.5, tone.Sub); foreach (var x in new[] { playerName, playerState }) { x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; x.Width = 104; }
        var text = new StackPanel(); text.Children.Add(playerName); text.Children.Add(playerState);
        playerText = Across(6, text, Glyph("\uE70E", 10, tone.Sub)); var b = playerButton = Flat(Across(11, playerIcon, playerText), OpenPlayers, tone.Fill, tone.Text, 10, 48);
        b.HorizontalContentAlignment = HorizontalAlignment.Left; b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new Thickness(12, 0, 12, 14); AutomationProperties.SetHelpText(b, "Chooses the player Luma follows"); return b;
    }
    void ShowPlayer()
    {
        if (playerButton == null) return;
        string id = clock.IsRunning ? prefs.Follow : PlayerId is { } now ? youTubeMusicIn == now || prefs.Follow == YouTubeMusic ? YouTubeMusic : now : prefs.Follow, name = clock.IsRunning && prefs.Follow == "" ? "Automatic" : clock.IsRunning ? NameOf(prefs.Follow) : PlayerName;
        string state = clock.IsRunning ? "Playing the demo" : title == "" ? "Waiting for music" : playing ? "Playing" : "Paused";
        // Called ten times a second, so nothing is touched until something is different.
        string all = id + "|" + name + "|" + state; if (all == playerShown) return; playerShown = all;
        playerIcon.Child = Badge(id, 22, tone.Text); playerName.Text = name; playerState.Text = state; AutomationProperties.SetName(playerButton, $"Player: {name}, {state}"); playerButton.ToolTip = narrow ? $"{name} · {state}" : "Choose which player Luma follows";
    }
    void OpenPlayers()
    {
        if (playerMenu?.IsOpen == true) { playerMenu.IsOpen = false; return; }
        var sessions = new List<(string Id, bool Playing)>(); try { if (manager != null) sessions = manager.GetSessions().Select(x => (x.SourceAppUserModelId, x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)).ToList(); } catch (Exception) { /* The usual ones are still offered. */ }
        PlayerMenu(sessions); playerMenu!.IsOpen = true;
    }
    void PlayerMenu(List<(string Id, bool Playing)> sessions)
    {
        var look = room ?? (DarkWindows() ? Night : Day); var rows = new StackPanel();
        var head = Label("Follow", 12, look.Sub, true); head.Margin = new Thickness(10, 4, 10, 6); rows.Children.Add(head);
        string State(string chosen, string missing) { var fit = sessions.Where(x => Follows(chosen, x.Id)).ToArray(); return fit.Any(x => x.Playing) ? "Playing" : fit.Length > 0 ? "Paused" : missing; }
        Row("", "Automatic", "Whatever is playing"); Row("Spotify", "Spotify", State("Spotify", "Not open")); Row(YouTubeMusic, YouTubeMusic, State(YouTubeMusic, "In your browser"));
        foreach (string id in sessions.Select(x => x.Id).Append(prefs.Follow).Where(x => x != "" && x != YouTubeMusic && !IsSpotify(x) && !IsBrowser(x)).Distinct()) Row(id, NameOf(id), State(id, "Not open"));
        void Row(string id, string name, string state)
        {
            bool on = prefs.Follow == id; var icon = new Border { Child = Badge(id, 26, look.Text), Width = 26, Height = 26 };
            var text = new StackPanel { Width = 140, VerticalAlignment = VerticalAlignment.Center }; foreach (var x in new[] { Label(name, 14, look.Text, on), Label(state, 12, look.Sub) }) { x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; text.Children.Add(x); }
            var tick = Glyph("\uE73E", 13, look.Link); tick.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            var b = Flat(Across(12, icon, text, tick), () => Follow(id), on ? look.Chosen : "#00FFFFFF", look.Text, 9, 50); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(10, 0, 10, 0); b.Margin = new Thickness(0, 0, 0, 2);
            AutomationProperties.SetName(b, $"{name}, {state}" + (on ? ", selected" : "")); rows.Children.Add(b);
        }
        var card = new Border { Child = rows, Background = Brush(look.Card), BorderBrush = Brush(look.Edge), BorderThickness = new Thickness(1), CornerRadius = Cut(14), Padding = new Thickness(7), Margin = new Thickness(14, 14, 14, 8), Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = .35 } };
        System.Windows.Documents.TextElement.SetFontFamily(card, studio?.FontFamily ?? Shape.Sans); var slide = new TranslateTransform(); card.RenderTransform = slide;
        playerMenu = new Popup { Child = card, PlacementTarget = playerButton, Placement = PlacementMode.Top, HorizontalOffset = -14, StaysOpen = false, AllowsTransparency = true };
        playerMenu.Opened += (_, _) => { card.To(OpacityProperty, 1, .16, 0); slide.To(TranslateTransform.YProperty, 0, .28, 8); rows.Children.OfType<Button>().FirstOrDefault(x => AutomationProperties.GetName(x).EndsWith("selected"))?.Focus(); };
        card.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { playerMenu!.IsOpen = false; playerButton?.Focus(); e.Handled = true; } };
    }
    async void Follow(string id)
    {
        if (playerMenu != null) playerMenu.IsOpen = false;
        prefs.Follow = id; lost = null; Apply(); if (clock.IsRunning) return;
        if (busy) again = true; else await Poll(); Draw(); Pace();
    }
}
