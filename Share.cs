using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Area = System.Drawing.Rectangle;

namespace Luma;

/// <summary>
/// One window nobody sees, on which the words of every other window are drawn. Drawing words is cheap; handing a finished window to
/// Windows is not, and a PC without a graphics card of its own manages one of those per refresh far more reliably than two or three.
/// Windows' compositor then shows each part of the sheet where it belongs, on as many displays as needed, at no cost to the app.
/// </summary>
sealed unsafe class Sheet : IDisposable
{
    [DllImport("dcomp.dll")] static extern int DCompositionCreateDevice(IntPtr dxgi, in Guid iid, out IntPtr device);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, in int value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, in Margins margins);
    [StructLayout(LayoutKind.Sequential)] struct Margins { public int Left, Right, Top, Bottom; }

    /// <summary>Words on the sheet, and the windows they appear in. Everything is in pixels.</summary>
    public sealed class Part(string key, LyricView words, Area place, (IntPtr Window, int X, int Y)[] targets, LyricView[] own)
    {
        public readonly string Key = key; public readonly LyricView Words = words; public readonly Area Place = place; public readonly LyricView[] Own = own;
        internal readonly (IntPtr Window, int X, int Y)[] Targets = targets; internal readonly List<IntPtr> Held = new(); internal readonly DateTime Made = DateTime.UtcNow;
        /// <summary>Set once the words show in their windows.</summary>
        public bool Shown;
    }

    /// <summary>Turned off for good once Windows has refused. Every window then draws for itself.</summary>
    public static bool Works = true;
    public readonly List<Part> Parts = new(); public Area Bounds { get; private set; }
    readonly Window window; readonly Canvas canvas = new(); readonly IntPtr handle; IntPtr device, surface;

    // The numbers are the places of the methods in dcomp.h. IDCompositionDevice: 3 Commit, 6 CreateTargetForHwnd, 7 CreateVisual,
    // 11 CreateSurfaceFromHwnd, 26 CheckDeviceState. IDCompositionTarget: 3 SetRoot. IDCompositionVisual: 4 SetOffsetX, 6 SetOffsetY,
    // 14 SetClip, 15 SetContent.
    static void* Slot(IntPtr of, int n) => (*(void***)of)[n];
    static void Ok(int result) { if (result < 0) Marshal.ThrowExceptionForHR(result); }

    public Sheet(Area bounds)
    {
        window = new Window { Content = canvas, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = Brushes.Transparent, Width = 10, Height = 10, Left = -20000, Top = -20000, Title = "Luma words" };
        try
        {
            handle = new WindowInteropHelper(window).EnsureHandle(); HwndSource.FromHwnd(handle).CompositionTarget.BackgroundColor = Colors.Transparent;
            Ok(DwmExtendFrameIntoClientArea(handle, new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 }));
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x80000 | 0x08000000 | 0x80 | 0x20); SetLayeredWindowAttributes(handle, 0, 255, 2);
            // Hidden from view, yet still drawn. Windows would stop drawing whatever lies outside the displays.
            Ok(DwmSetWindowAttribute(handle, 13, 1, 4)); window.Show(); Fit(bounds);
            IntPtr made; Ok(DCompositionCreateDevice(IntPtr.Zero, new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"), out device));
            Ok(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)Slot(device, 11))(device, handle, &made)); surface = made;
        }
        catch { Dispose(); throw; }
    }
    public void Fit(Area bounds)
    {
        if (bounds == Bounds) return; Bounds = bounds;
        for (int pass = 0; pass < 2; pass++) SetWindowPos(handle, new IntPtr(1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x10);
    }
    /// <summary>Puts words on the sheet. They appear in their windows once <see cref="Show"/> is called, after the first frame has been drawn.</summary>
    public Part Add(string key, LyricView words, Area place, (IntPtr Window, int X, int Y)[] targets, LyricView[] own, Rect inner)
    {
        double scale = VisualTreeHelper.GetDpi(window).DpiScaleX, theirs = VisualTreeHelper.GetDpi(own[0]).DpiScaleX;
        // Words are laid out for the scaling of the display they appear on.
        words.LayoutTransform = Math.Abs(scale - theirs) < .001 ? Transform.Identity : new ScaleTransform(theirs / scale, theirs / scale); words.Stands = own;
        words.Width = inner.Width; words.Height = inner.Height; Canvas.SetLeft(words, inner.X * theirs / scale); Canvas.SetTop(words, inner.Y * theirs / scale);
        var frame = new Canvas { ClipToBounds = true, Width = place.Width / scale, Height = place.Height / scale }; frame.Children.Add(words);
        Canvas.SetLeft(frame, place.X / scale); Canvas.SetTop(frame, place.Y / scale); canvas.Children.Add(frame);
        var part = new Part(key, words, place, targets, own); Parts.Add(part); return part;
    }
    public void Show(Part part)
    {
        float* clip = stackalloc float[4] { part.Place.Left, part.Place.Top, part.Place.Right, part.Place.Bottom };
        foreach (var (target, x, y) in part.Targets)
        {
            IntPtr made; Ok(((delegate* unmanaged<IntPtr, IntPtr, int, IntPtr*, int>)Slot(device, 6))(device, target, 1, &made)); var over = made; part.Held.Add(over);
            Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)Slot(device, 7))(device, &made)); var visual = made; part.Held.Add(visual);
            Ok(((delegate* unmanaged<IntPtr, IntPtr, int>)Slot(visual, 15))(visual, surface));
            Ok(((delegate* unmanaged<IntPtr, float*, int>)Slot(visual, 14))(visual, clip));
            Ok(((delegate* unmanaged<IntPtr, float, int>)Slot(visual, 4))(visual, x - part.Place.X)); Ok(((delegate* unmanaged<IntPtr, float, int>)Slot(visual, 6))(visual, y - part.Place.Y));
            Ok(((delegate* unmanaged<IntPtr, IntPtr, int>)Slot(over, 3))(over, visual));
        }
        Commit(); part.Shown = true;
    }
    public void Remove(Part part)
    {
        Parts.Remove(part); Release(part); if (canvas.Children.OfType<Canvas>().FirstOrDefault(x => x.Children.Contains(part.Words)) is { } frame) { frame.Children.Clear(); canvas.Children.Remove(frame); }
        part.Words.Host = null; Commit();
    }
    static void Release(Part part) { for (int i = part.Held.Count - 1; i >= 0; i--) Marshal.Release(part.Held[i]); part.Held.Clear(); }
    void Commit() => Ok(((delegate* unmanaged<IntPtr, int>)Slot(device, 3))(device));
    /// <summary>False once a graphics driver restart has thrown the shared picture away.</summary>
    public bool Alive { get { int valid = 0; return device != IntPtr.Zero && ((delegate* unmanaged<IntPtr, int*, int>)Slot(device, 26))(device, &valid) >= 0 && valid != 0; } }
    public void Dispose()
    {
        foreach (var x in Parts) { Release(x); x.Words.Host = null; } Parts.Clear();
        if (surface != IntPtr.Zero) Marshal.Release(surface);
        if (device != IntPtr.Zero) { try { Commit(); } catch (Exception) { /* The device is going away anyway. */ } Marshal.Release(device); }
        surface = device = IntPtr.Zero; window.Close();
    }
}

public partial class Player
{
    Sheet? sheet; bool wallWords = true; string stageAt = ""; DateTime stageMoved;
    IEnumerable<Sheet.Part> SheetParts => sheet?.Parts ?? Enumerable.Empty<Sheet.Part>();
    /// <summary>The skyline and the water reach down to the edge of the display, so on the wallpaper those looks get all of it.</summary>
    bool Deep => prefs.Style is "Tide" or "Skyline";

    sealed record Wanted(string Key, System.Drawing.Size Size, (IntPtr, int, int)[] Targets, LyricView[] Own, Func<LyricView> Make, Rect Inner);

    /// <summary>Runs with the slow timer: works out which words belong on the sheet, and moves only what has changed.</summary>
    void Compose()
    {
        if (!Sheet.Works) return;
        try
        {
            if (sheet is { Alive: false }) DropSheet();
            var wanted = new List<Wanted>();
            // While other windows hide the wallpaper on every display there is nothing to draw for it, and one window alone needs no sheet.
            if (walls.Count > covered.Count) foreach (var group in System.Windows.Forms.Screen.AllScreens.Where(x => walls.TryGetValue(x.DeviceName, out var w) && w.ActualHeight > 20).GroupBy(x => x.Bounds.Size))
            {
                int all = group.Key.Height, top = (int)(all * .2), high = all - top * (Deep ? 1 : 2); var windows = group.Select(x => walls[x.DeviceName]).ToArray(); double scale = VisualTreeHelper.GetDpi(windows[0]).DpiScaleX;
                wanted.Add(new("wall", new(group.Key.Width, high), windows.Select(x => (new WindowInteropHelper(x).Handle, 0, top)).ToArray(), windows.Select(x => ((Vista)x.Content).Lyrics).ToArray(),
                    () => new LyricView { Wall = true }, new(0, (all * .25 - top) / scale, group.Key.Width / scale, all * .5 / scale)));
            }
            // A see-through window that draws for itself has every frame copied back out of the graphics card, so even a single overlay belongs here.
            foreach (var group in mirrors.Values.Where(x => x.IsVisible).Select(x => (Window: x, Handle: new WindowInteropHelper(x).Handle)).Select(x => { GetWindowRect(x.Handle, out var r); return (x.Window, x.Handle, Size: new System.Drawing.Size(r.Right - r.Left, r.Bottom - r.Top)); }).Where(x => x.Size.Height > 10).GroupBy(x => x.Size))
            {
                double scale = VisualTreeHelper.GetDpi(group.First().Window).DpiScaleX;
                wanted.Add(new("overlay", group.Key, group.Select(x => (x.Handle, 0, 0)).ToArray(), group.Select(x => (LyricView)x.Window.Content).ToArray(), () => new LyricView { Overlay = true, ClipToBounds = true }, new(0, 0, group.Key.Width / scale, group.Key.Height / scale)));
            }
            if (wanted.Count == 1 && wanted[0] is { Key: "wall", Own.Length: 1 } && StageWanted() == null) wanted.Clear();
            if (wanted.Count > 0 && StageWanted() is { } stage) wanted.Add(stage);
            if (wanted.Count == 0) { DropSheet(); return; }

            // In columns no higher than the display, starting at whichever display leaves room for all of them.
            var screens = System.Windows.Forms.Screen.AllScreens.OrderByDescending(x => x.Primary).ToArray(); (List<Area> Places, Area Bounds)? found = null;
            while (found == null && wanted.Count > 0) { found = screens.Select(x => Arrange(wanted, x.Bounds, screens)).FirstOrDefault(x => x != null); if (found == null) wanted.RemoveAt(wanted.Count - 1); }
            if (found is not { } plan) { DropSheet(); return; }

            string Name(int i) => $"{wanted[i].Key} {plan.Places[i]} {wanted[i].Inner} {string.Join(",", wanted[i].Targets)} {string.Join(",", wanted[i].Own.Select(x => x.GetHashCode()))}";
            var names = Enumerable.Range(0, wanted.Count).Select(Name).ToArray();
            foreach (var part in SheetParts.Where(x => !names.Contains(x.Key)).ToArray()) TakeOff(part);
            sheet ??= new(plan.Bounds); sheet.Fit(plan.Bounds);
            for (int i = 0; i < wanted.Count; i++)
            {
                if (sheet.Parts.Any(x => x.Key == names[i])) continue;
                var words = wanted[i].Make(); words.Visibility = words.Sample || wallWords ? Visibility.Visible : Visibility.Hidden; words.Host = this; sheet.Add(names[i], words, plan.Places[i], wanted[i].Targets, wanted[i].Own, wanted[i].Inner);
            }
            // New words are on the sheet for a few frames before they take over, so nothing blinks.
            foreach (var part in sheet.Parts.Where(x => !x.Shown && (DateTime.UtcNow - x.Made).TotalMilliseconds > 80).ToArray()) { sheet.Show(part); foreach (var own in part.Own) { own.Host = null; own.Redraw(); } }
        }
        catch (Exception) { Sheet.Works = false; DropSheet(); }

        static (List<Area>, Area)? Arrange(List<Wanted> parts, Area start, System.Windows.Forms.Screen[] screens)
        {
            var places = new List<Area>(); int x = 0, y = 0, wide = 0, high = 0;
            foreach (var part in parts)
            {
                if (y > 0 && y + part.Size.Height > start.Height) { x += wide; y = wide = 0; }
                var place = new Area(new(x, y), part.Size); var there = place; there.Offset(start.Location);
                if (screens.Sum(s => { var seen = Area.Intersect(s.Bounds, there); return (long)seen.Width * seen.Height; }) < (long)there.Width * there.Height) return null;
                places.Add(place); y += part.Size.Height; wide = Math.Max(wide, part.Size.Width); high = Math.Max(high, y);
            }
            return (places, new(start.X, start.Y, x + wide, high));
        }
    }
    /// <summary>The words in Luma's own window join in while the page stands still. During a change of page or size the window draws them itself.</summary>
    Wanted? StageWanted()
    {
        if (!ShellShown || buried || Deep || tab != 0 || shell == null || sample is not { IsVisible: true } view || view.ActualWidth < 40 || view.ActualHeight < 40) { stageAt = ""; return null; }
        double scale = VisualTreeHelper.GetDpi(view).DpiScaleX; var at = view.TranslatePoint(new Point(-6, -40), studio); var size = new Size(view.ActualWidth + 24, view.ActualHeight + 52);
        string now = $"{at} {size} {view.GetHashCode()}"; if (now != stageAt || view.Opacity < 1) { stageAt = now; stageMoved = DateTime.UtcNow; }
        if ((DateTime.UtcNow - stageMoved).TotalMilliseconds < 500) return null;
        // The window may start its words on part of a pixel. The sheet does the same, or every edge would come out a little softer.
        double left = at.X * scale, high = at.Y * scale;
        return new("stage", new((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale)), [(new WindowInteropHelper(studio!).Handle, (int)Math.Round(left), (int)Math.Round(high))], [view],
            () => new LyricView { Sample = true, Wall = true }, new(6 + (left - Math.Round(left)) / scale, 40 + (high - Math.Round(high)) / scale, view.ActualWidth, view.ActualHeight));
    }
    /// <summary>Words end at the sidebar and above the player bar, just as they do when the sheet shows them. The water and the skyline carry on behind both.</summary>
    void TrimStage()
    {
        if (sample == null) return; if (Deep) DropStage();
        sample.Clip = Deep || sample.ActualWidth < 1 ? null : new RectangleGeometry(new Rect(-6, -40, sample.ActualWidth + 24, sample.ActualHeight + 52));
    }
    void TakeOff(Sheet.Part part)
    {
        foreach (var own in part.Own) { own.Host = this; own.Fresh = true; own.Redraw(); }
        sheet!.Remove(part);
    }
    /// <summary>Called right before the page or the size of Luma's window changes.</summary>
    void DropStage() { stageAt = ""; if (SheetParts.FirstOrDefault(x => x.Words.Sample) is { } part) try { TakeOff(part); } catch (Exception) { Sheet.Works = false; DropSheet(); } }
    void DropSheet()
    {
        if (sheet == null) return; var gone = sheet; sheet = null;
        foreach (var part in gone.Parts) foreach (var own in part.Own) { own.Host = this; own.Fresh = true; own.Redraw(); }
        gone.Dispose();
    }
}
