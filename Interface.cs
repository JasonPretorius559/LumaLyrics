using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using Windows.Media.Control;

namespace Luma;

public partial class Player
{
    double lyricSize => prefs.Size;
    bool mini; bool scene => prefs.Scene;
    string last = "";
    async void LoadCover(GlobalSystemMediaTransportControlsSessionMediaProperties props)
    {
        Cover.Background = null;
        try
        {
            if (props.Thumbnail == null) { coverScene = null; RefreshBackdrops(); return; }
            using var stream = await props.Thumbnail.OpenReadAsync();
            if (props.Title != title || props.Artist != artist || clock.IsRunning || stream.Size > 12000000) return;
            using var input = stream.AsStreamForRead();
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.DecodePixelWidth = 128;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = input;
            bitmap.EndInit();
            bitmap.Freeze();
            art = Palette(bitmap); Cover.Background = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
            coverScene = Diffuse(bitmap); RefreshBackdrops();
        }
        catch (Exception) { /* Keep the waveform when a player has no readable artwork. */ }
    }
    static string TimeLabel(double t) => $"{(int)Math.Max(0, t) / 60}:{(int)Math.Max(0, t) % 60:00}";
    void Draw()
    {
        if (clock.IsRunning) seconds = clock.Elapsed.TotalSeconds % duration;
        bool lyrics = cues.Length > 0;
        Song.Text = title == "" ? "Luma Lyrics" : title;
        Artist.Text = title == "" ? "Windows media" : artist == "" ? "Now playing" : artist;
        int i = Array.FindLastIndex(cues, c => c.Time <= seconds + shift);
        Previous.Visibility = lyrics && !mini ? Visibility.Visible : Visibility.Collapsed;
        Previous.Text = i > 0 ? cues[i - 1].Text : " ";
        Scenery.Visibility = scene && !mini ? Visibility.Visible : Visibility.Collapsed;
        Scenery.Opacity = lyrics ? .62 : 1;
        Stage.Margin = new Thickness(0, mini ? 10 : 5, !lyrics && scene && !mini ? 200 : 0, mini ? 0 : 5);
        Line.FontSize = lyrics ? (mini ? Math.Min(26, lyricSize) : lyricSize) : (mini ? 20 : 30);
        Next.FontSize = lyrics ? 18 : 15;
        Next.Visibility = mini ? Visibility.Collapsed : Visibility.Visible;
        if (lyrics)
        {
            Line.Text = i < 0 || cues[i].Text == "" ? "♫" : cues[i].Text;
            Next.Text = i + 1 < cues.Length ? cues[i + 1].Text : " ";
        }
        else if (title == "")
        {
            Line.Text = "Ready when you are";
            Next.Text = "Play a song or preview the lyrics here.";
        }
        else if (!online)
        {
            Line.Text = "Follow along";
            Next.Text = "Find synced lyrics online or open a local LRC file.";
        }
        else if (pending != null)
        {
            Line.Text = "Finding lyrics…"; Next.Text = detail;
        }
        else
        {
            Line.Text = "Lyrics unavailable";
            Next.Text = message == "Secure connections failed" ? "Can’t reach either provider. Check your network or open an LRC file." : detail;
        }
        UpdateViews(lyrics); UpdateSource();
        if (last != Line.Text)
        {
            last = Line.Text;
            if (IsLoaded && SystemParameters.ClientAreaAnimation)
                Line.BeginAnimation(OpacityProperty, new DoubleAnimation(.58, 1, TimeSpan.FromMilliseconds(190)));
        }
        Elapsed.Text = TimeLabel(seconds);
        Total.Text = duration > 0 ? TimeLabel(duration) : "–:––";
        if (!drawing) Progress.Width = duration > 0 ? Math.Clamp(seconds / duration, 0, 1) * Rail.ActualWidth : 0;
        Demo.Visibility = clock.IsRunning ? Visibility.Collapsed : Visibility.Visible;
        Net.Content = clock.IsRunning ? "Back to live" : online ? "Online  ·  On" : "Find lyrics";
        Net.ToolTip = clock.IsRunning ? "Follow your player" : online ? "Turn off automatic lyric lookup" : "Enable automatic lyric lookup";
    }
    void Primary(object sender, RoutedEventArgs e)
    {
        if (clock.IsRunning) PreviewSong(sender, e);
        else Online(sender, e);
    }
    void Fold(object s, RoutedEventArgs e)
    {
        mini = !mini;
        Width = mini ? 488 : 690;
        Tools.Visibility = mini ? Visibility.Collapsed : Visibility.Visible;
        Stage.MinHeight = mini ? 40 : 166;
        Compact.Content = mini ? "\uE740" : "\uE73F";
        Compact.ToolTip = mini ? "Full view" : "Compact view";
        Draw();
    }
    void RenderSamples()
    {
        Show(); timer.Stop();
        void Save(string name)
        {
            Draw(); UpdateLayout(); Draw(); UpdateLayout();
            Line.BeginAnimation(OpacityProperty, null);
            var root = (FrameworkElement)Content;
            var bmp = new RenderTargetBitmap((int)root.ActualWidth + 18, (int)root.ActualHeight + 18, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var output = File.Create(name + ".png"); png.Save(output);
        }
        Save("Welcome");
        PreviewSong(null!, null!); clock.Stop(); Demo.Content = "Preview"; seconds = 8; Save("Lyrics");
        prefs.Style = "Constellation"; seconds = 5.5; Save("Stars");
        prefs.Style = "Messages"; Save("Messages");
        prefs.Style = "Magnetic Rose"; Save("Rose");
        prefs.Style = "Classic";

        Fold(null!, null!); Save("Mini"); Close();
    }
}
