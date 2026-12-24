using System;
using System.Windows.Media;
using Windows.System.Power;
using Forms = System.Windows.Forms;

namespace Luma;

/// <summary>Fits the animation to the machine: its refresh rate, graphics, power source and how well it is keeping up.</summary>
public partial class Player
{
    /// <summary>0 draws everything, 1 leaves out blur, 2 draws everything in its simplest form.</summary>
    int quality; int strain, slow;
    bool plain, saving, battery, locked;
    double cap, vsync = 1000 / 60d; TimeSpan lastDrawn, windowStart; int windowFrames;
    DateTime tuned, eased;
    /// <summary>Notices power and graphics changes. Runs with the slow timer, every two seconds.</summary>
    void Tune()
    {
        if ((DateTime.UtcNow - tuned).TotalSeconds < 2) return; tuned = DateTime.UtcNow;
        plain = RenderCapability.Tier >> 16 == 0 || Forms.SystemInformation.TerminalServerSession;
        battery = Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Offline;
        try { saving = PowerManager.EnergySaverStatus == EnergySaverStatus.On; } catch (Exception) { saving = false; }
        // A busy moment passes, so try the fuller look again now and then.
        if (strain > 0 && (DateTime.UtcNow - eased).TotalSeconds > 45) { strain--; eased = DateTime.UtcNow; }
        Settle();
    }
    void Settle()
    {
        (quality, cap) = Fit(prefs.Smoothness, plain, saving, battery, strain);
    }
    /// <summary>Smoothness is 0 for automatic, 1 for the smoothest and 2 to save power.</summary>
    static (int Quality, double Cap) Fit(int smoothness, bool plain, bool saving, bool battery, int strain) =>
        smoothness == 1 ? (0, 0) : smoothness == 2 || plain || saving || strain >= 3 ? (2, 30) : (strain, battery ? 60 : 0);

    /// <summary>Building a page or a window holds up a few frames. That says nothing about the lyrics, so counting starts again.</summary>
    void Calm() { windowStart = lastDrawn; windowFrames = 0; slow = 0; }

    /// <summary>Decides whether this refresh is drawn, and steps the look down when frames keep arriving late.</summary>
    bool Due(TimeSpan at)
    {
        double gap = (at - lastFrame).TotalMilliseconds; lastFrame = at;
        if (gap is > 3 and < 40) vsync = gap < vsync ? vsync + (gap - vsync) * .2 : vsync + (Math.Min(gap, vsync * 1.25) - vsync) * .01;
        double since = (at - lastDrawn).TotalMilliseconds;
        // Rounds to whole refreshes, so motion stays even on 75, 120, 144 and 165 Hz displays.
        if (cap > 0 && since < 800 / cap) return false;
        lastDrawn = at;
        if (since > 250) { windowStart = at; windowFrames = 0; return true; }
        windowFrames++;
        double span = (at - windowStart).TotalMilliseconds;
        if (span < 4000) return true;
        double aim = cap > 0 ? Math.Max(vsync, Math.Ceiling(800 / cap / vsync) * vsync) : vsync;
        // High refresh rates have room to spare: only step in when motion is no longer smooth to the eye.
        slow = span / windowFrames > Math.Max(aim * 1.3, 21) ? slow + 1 : 0;
        // One rough patch can come from another app. Two in a row mean this PC needs a lighter look. Half the rate is the last resort:
        // it only looks better than what there is when that is hardly more than half already.
        if (slow >= 2 && (strain < 2 || strain == 2 && span / windowFrames > 27) && prefs.Smoothness == 0) { slow = 0; strain++; eased = DateTime.UtcNow; Settle(); }
        windowStart = at; windowFrames = 0; return true;
    }
    static bool TestPace() => Fit(0, false, false, false, 0) == (0, 0) && Fit(0, false, false, true, 0) == (0, 60) && Fit(0, false, false, true, 1) == (1, 60) &&
        Fit(0, true, false, false, 0) == (2, 30) && Fit(0, false, true, true, 0) == (2, 30) && Fit(0, false, false, false, 2) == (2, 0) && Fit(0, false, false, false, 3) == (2, 30) && Fit(1, true, true, true, 2) == (0, 0) && Fit(2, false, false, false, 0) == (2, 30);
}
