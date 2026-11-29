using AltGuard.Core.Config;

namespace AltGuard.Core.Overlay;

/// <summary>
/// Pure placement of the overlay window. The overlay must never intersect a capture region (slot rect or tooltip rect,
/// each inflated by a margin) so that it can never influence what is captured, and it never covers the item tooltip.
/// </summary>
public static class OverlayPlacement
{
    /// <summary>Clearance kept around the slot and the tooltip band (px).</summary>
    public const int Margin = 8;

    private static readonly OverlayPosition[] Order =
    {
        OverlayPosition.BelowSlot, OverlayPosition.LeftOfSlot, OverlayPosition.RightOfSlot, OverlayPosition.ScreenTopLeft,
    };

    /// <summary>True when the two rectangles share at least one pixel (touching edges do not intersect).</summary>
    public static bool Intersects(RectI a, RectI b)
        => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    /// <summary>Grows a rectangle on every side without clamping.</summary>
    public static RectI Grow(RectI r, int px) => new(r.X - px, r.Y - px, r.W + 2 * px, r.H + 2 * px);

    private static RectI ClampInto(RectI r, RectI screen)
    {
        int x = Math.Clamp(r.X, screen.X, Math.Max(screen.X, screen.X + screen.W - r.W));
        int y = Math.Clamp(r.Y, screen.Y, Math.Max(screen.Y, screen.Y + screen.H - r.H));
        return new RectI(x, y, r.W, r.H);
    }

    private static bool Free(RectI cand, RectI screen, RectI? slot, RectI? tooltip, int margin)
    {
        if (cand.X < screen.X || cand.Y < screen.Y || cand.X + cand.W > screen.X + screen.W || cand.Y + cand.H > screen.Y + screen.H)
            return false;
        if (slot is { IsValid: true } s && Intersects(cand, Grow(s, margin))) return false;
        if (tooltip is { IsValid: true } t && Intersects(cand, Grow(t, margin))) return false;
        return true;
    }

    private static RectI? Candidate(OverlayPosition anchor, int w, int h, RectI? slot, RectI screen, int margin, bool centerBelow)
    {
        if (anchor == OverlayPosition.ScreenTopLeft) return new RectI(screen.X, screen.Y, w, h);
        if (slot is not { IsValid: true } s) return null;
        return anchor switch
        {
            OverlayPosition.BelowSlot => new RectI(centerBelow ? s.X + (s.W - w) / 2 : s.X, s.Y + s.H + margin, w, h),
            OverlayPosition.LeftOfSlot => new RectI(s.X - margin - w, s.Y, w, h),
            _ => new RectI(s.X + s.W + margin, s.Y, w, h),
        };
    }

    /// <summary>
    /// Window rectangle (w x h) anchored at <paramref name="preferred"/>; when it is off screen or touches the inflated
    /// slot/tooltip regions the other anchors are tried in the order Below, Left, Right, ScreenTopLeft. Null when nothing fits
    /// (the caller hides the overlay). With <paramref name="centerBelow"/> the BelowSlot anchor centres the window horizontally under the slot
    /// (otherwise it is left-aligned with the slot); the result is still clamped to the screen and checked against the inflated regions.
    /// </summary>
    public static RectI? Place(OverlayPosition preferred, int w, int h, RectI? slot, RectI? tooltip, RectI screen, int margin = Margin, bool centerBelow = false)
    {
        if (w <= 0 || h <= 0 || !screen.IsValid) return null;
        var tried = new List<OverlayPosition> { preferred };
        foreach (var a in Order) if (a != preferred) tried.Add(a);
        foreach (var anchor in tried)
        {
            var c = Candidate(anchor, w, h, slot, screen, margin, centerBelow);
            if (c is not RectI cand) continue;
            cand = ClampInto(cand, screen);
            if (Free(cand, screen, slot, tooltip, margin)) return cand;
        }
        return null;
    }

    private static RectI? FirstFree(IEnumerable<RectI> candidates, RectI? slot, RectI? tooltip, RectI screen, int margin)
    {
        foreach (var c in candidates)
        {
            var cand = ClampInto(c, screen);
            if (Free(cand, screen, slot, tooltip, margin)) return cand;
        }
        return null;
    }

    /// <summary>Screen corners as a last resort for larger panels.</summary>
    private static IEnumerable<RectI> Corners(int w, int h, RectI screen)
    {
        yield return new RectI(screen.X, screen.Y, w, h);
        yield return new RectI(screen.X + screen.W - w, screen.Y, w, h);
        yield return new RectI(screen.X, screen.Y + screen.H - h, w, h);
        yield return new RectI(screen.X + screen.W - w, screen.Y + screen.H - h, w, h);
    }

    /// <summary>
    /// Placement for the instruction panel. With a known slot the badge anchors apply, then the screen corners; before the
    /// slot is known (wizard step 1) it sits up-left of the cursor, then the other sides of the cursor, then the corners.
    /// Known regions (<paramref name="slot"/> and <paramref name="tooltip"/> may be of a previous profile) are always avoided.
    /// </summary>
    public static RectI? PlaceInstruction(OverlayPosition preferred, int w, int h, RectI? slot, RectI? tooltip, (int X, int Y) cursor,
        bool slotAnchored, RectI screen, int margin = Margin)
    {
        if (w <= 0 || h <= 0 || !screen.IsValid) return null;
        if (slotAnchored && slot is { IsValid: true })
            return Place(preferred, w, h, slot, tooltip, screen, margin) ?? FirstFree(Corners(w, h, screen), slot, tooltip, screen, margin);
        var list = new List<RectI>
        {
            new(cursor.X - w - 30, cursor.Y - h - 30, w, h),
            new(cursor.X + 40, cursor.Y - h - 30, w, h),
            new(cursor.X - w - 30, cursor.Y + 40, w, h),
            new(cursor.X + 40, cursor.Y + 40, w, h),
        };
        list.AddRange(Corners(w, h, screen));
        return FirstFree(list, slot, tooltip, screen, margin);
    }

    /// <summary>
    /// Placement for the preset popup. Tries right/below of the cursor, then the other cursor quadrants, then the four sides of the
    /// slot, then the screen's top-left (then the other corners). Every candidate is clamped to the screen and must stay clear of the
    /// slot and tooltip regions inflated by <paramref name="margin"/>. Null when nothing fits.
    /// </summary>
    public static RectI? PlacePopup(int w, int h, (int X, int Y) cursor, RectI? slot, RectI? tooltip, RectI screen, int margin = Margin, int offset = 16)
    {
        if (w <= 0 || h <= 0 || !screen.IsValid) return null;
        var list = new List<RectI>
        {
            new(cursor.X + offset, cursor.Y + offset, w, h),
            new(cursor.X - w - offset, cursor.Y + offset, w, h),
            new(cursor.X + offset, cursor.Y - h - offset, w, h),
            new(cursor.X - w - offset, cursor.Y - h - offset, w, h),
        };
        if (slot is { IsValid: true } s)
        {
            list.Add(new RectI(s.X, s.Y + s.H + margin, w, h));
            list.Add(new RectI(s.X - margin - w, s.Y, w, h));
            list.Add(new RectI(s.X + s.W + margin, s.Y, w, h));
            list.Add(new RectI(s.X, s.Y - margin - h, w, h));
        }
        list.AddRange(Corners(w, h, screen));
        return FirstFree(list, slot, tooltip, screen, margin);
    }
}
