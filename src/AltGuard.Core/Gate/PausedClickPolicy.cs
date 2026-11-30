using AltGuard.Core.Config;

namespace AltGuard.Core.Gate;

/// <summary>
/// Decides which left clicks pass while the gate is Paused (the stash / inventory window is closed). Clicks away from the item
/// pass. Clicks near the item (the "danger zone": the slot inflated by twice its larger side on every side, so multi-cell items
/// whose highlight reaches beyond the selected slot are covered) pass only when a frame captured AFTER the cursor last moved
/// there plus the hover settle time still read the slot as Unknown with the anchor absent: the game needs a few frames to draw
/// the hover highlight, so an earlier frame proves nothing. Hook-thread use only, except <see cref="SetSlot"/> (any thread).
/// The move and click paths allocate nothing.
/// </summary>
public sealed class PausedClickPolicy
{
    private sealed record Zone(int X0, int Y0, int X1, int Y1);

    private volatile Zone? _zone;
    private double _lastMoveInZoneMs = double.PositiveInfinity;
    private bool _tracking;
    private bool _cursorInZone;

    /// <summary>The danger zone for a slot (null when the slot is unknown).</summary>
    public static RectI? ZoneFor(RectI? slot)
    {
        if (slot is not { IsValid: true } s) return null;
        int m = 2 * Math.Max(s.W, s.H);
        return new RectI(s.X - m, s.Y - m, s.W + 2 * m, s.H + 2 * m);
    }

    /// <summary>Sets the guarded slot. Without a slot there is no zone and every click counts as inside it (fail closed).</summary>
    public void SetSlot(RectI? slot)
    {
        var z = ZoneFor(slot);
        _zone = z is { } r ? new Zone(r.X, r.Y, r.X + r.W, r.Y + r.H) : null;
    }

    /// <summary>True when the point lies in the danger zone. Unknown zone = inside.</summary>
    public bool InZone(int x, int y)
    {
        var z = _zone;
        return z == null || (x >= z.X0 && x < z.X1 && y >= z.Y0 && y < z.Y1);
    }

    /// <summary>Forget the cursor tracking (call when the gate is seen outside Paused).</summary>
    public void Reset()
    {
        _tracking = false;
        _cursorInZone = false;
        _lastMoveInZoneMs = double.PositiveInfinity;
    }

    /// <summary>A mouse move while Paused: remembers when the cursor last moved inside the zone.</summary>
    public void OnMove(int x, int y, double nowMs)
    {
        bool inside = InZone(x, y);
        _tracking = true;
        _cursorInZone = inside;
        if (inside) _lastMoveInZoneMs = nowMs;
    }

    /// <summary>
    /// A left click while Paused: true = let it through. If the cursor was not seen moving into the zone (no move recorded,
    /// or the last move was elsewhere) the click time counts as the arrival, so the click is held.
    /// </summary>
    public bool ShouldPass(int x, int y, double nowMs, double confirmSlotCaptureMs, double hoverSettleMs)
    {
        if (!InZone(x, y)) return true;
        if (!_tracking || !_cursorInZone)
        {
            _tracking = true;
            _cursorInZone = true;
            _lastMoveInZoneMs = nowMs;
        }
        bool pass = Decide(true, confirmSlotCaptureMs, _lastMoveInZoneMs, hoverSettleMs);
        // A passed click can change the screen (for example open the stash under the cursor), so the next click near the
        // item again needs a frame captured after this one plus the settle time.
        if (pass) _lastMoveInZoneMs = nowMs;
        return pass;
    }

    /// <summary>The pure rule: outside the zone pass; inside, pass only when the confirming slot capture started at or after move + settle.</summary>
    public static bool Decide(bool inZone, double confirmSlotCaptureMs, double lastMoveInZoneMs, double hoverSettleMs)
    {
        if (!inZone) return true;
        if (double.IsNaN(confirmSlotCaptureMs) || double.IsNaN(lastMoveInZoneMs)) return false;
        return confirmSlotCaptureMs >= lastMoveInZoneMs + Math.Max(0, hoverSettleMs);
    }
}
