
namespace AltGuard.Core.Config;

/// <summary>Decides whether a remembered window rectangle may be restored.</summary>
public static class WindowBoundsRules
{
    /// <summary>Minimum overlap (px) with a screen working area so that the title bar can still be grabbed.</summary>
    public const int MinVisibleW = 120, MinVisibleH = 60;

    /// <summary>True when the rectangle is valid and overlaps at least one working area by <see cref="MinVisibleW"/> x <see cref="MinVisibleH"/> px.</summary>
    public static bool IsRestorable(RectI? bounds, IEnumerable<RectI> workingAreas)
    {
        if (bounds is not { IsValid: true } b) return false;
        foreach (var a in workingAreas)
        {
            if (!a.IsValid || !OverlapsEnough(b, a)) continue;
            return true;
        }
        return false;
    }

    private static bool OverlapsEnough(RectI b, RectI a)
    {
        int w = Math.Min(b.X + b.W, a.X + a.W) - Math.Max(b.X, a.X);
        int h = Math.Min(b.Y + b.H, a.Y + a.H) - Math.Max(b.Y, a.Y);
        return w >= MinVisibleW && h >= MinVisibleH;
    }
}
