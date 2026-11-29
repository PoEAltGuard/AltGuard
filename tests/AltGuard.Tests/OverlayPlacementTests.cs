using AltGuard.Core.Config;
using AltGuard.Core.Overlay;

namespace AltGuard.Tests;

public class OverlayPlacementTests
{
    private static readonly RectI Screen = new(0, 0, 1920, 1080);
    private static readonly RectI Slot = new(280, 364, 89, 171);
    private static readonly RectI Tip = new(174, 240, 300, 120);
    private static readonly RectI HighTip = new(174, 200, 300, 120);
    private const int W = 96, H = 22;

    private static void AssertClear(RectI r, RectI? slot, RectI? tip, RectI screen)
    {
        Assert.True(r.X >= screen.X && r.Y >= screen.Y && r.X + r.W <= screen.X + screen.W && r.Y + r.H <= screen.Y + screen.H, "inside screen");
        if (slot is RectI s) Assert.False(OverlayPlacement.Intersects(r, OverlayPlacement.Grow(s, OverlayPlacement.Margin)), "slot");
        if (tip is RectI t) Assert.False(OverlayPlacement.Intersects(r, OverlayPlacement.Grow(t, OverlayPlacement.Margin)), "tooltip");
    }

    [Fact]
    public void BelowSlot_IsDefaultAnchor_AndClearOfBothRegions()
    {
        var r = OverlayPlacement.Place(OverlayPosition.BelowSlot, W, H, Slot, Tip, Screen)!.Value;
        Assert.Equal(new RectI(280, 364 + 171 + OverlayPlacement.Margin, W, H), r);
        AssertClear(r, Slot, Tip, Screen);
    }

    [Fact]
    public void BelowSlot_Centered_UsesSlotWidthBadge_AndStaysClear()
    {
        var slot = new RectI(900, 400, 82, 171);
        var tip = new RectI(800, 276, 300, 120);
        // Badge as wide as the slot: left edge equals the slot's, sitting in the gap under it.
        var r = OverlayPlacement.Place(OverlayPosition.BelowSlot, 82, 20, slot, tip, Screen, centerBelow: true)!.Value;
        Assert.Equal(new RectI(900, 400 + 171 + OverlayPlacement.Margin, 82, 20), r);
        AssertClear(r, slot, tip, Screen);
        // Narrower and wider badges are centred on the slot.
        var narrow = OverlayPlacement.Place(OverlayPosition.BelowSlot, 64, 20, slot, tip, Screen, centerBelow: true)!.Value;
        Assert.Equal(900 + (82 - 64) / 2, narrow.X);
        var wide = OverlayPlacement.Place(OverlayPosition.BelowSlot, 140, 20, slot, tip, Screen, centerBelow: true)!.Value;
        Assert.Equal(900 + (82 - 140) / 2, wide.X);
        AssertClear(narrow, slot, tip, Screen);
        AssertClear(wide, slot, tip, Screen);
    }

    [Fact]
    public void BelowSlot_Centered_NeverIntersects_ForManyLayouts()
    {
        var rng = new Random(777);
        for (int i = 0; i < 20000; i++)
        {
            var screen = new RectI(0, 0, rng.Next(400, 2600), rng.Next(300, 1500));
            var slot = new RectI(rng.Next(-20, screen.W), rng.Next(-20, screen.H), rng.Next(40, 150), rng.Next(40, 250));
            RectI? tip = rng.Next(4) == 0 ? null : new RectI(slot.X + rng.Next(-250, 100), slot.Y + rng.Next(-250, 100), rng.Next(50, 400), rng.Next(30, 200));
            var r = OverlayPlacement.Place((OverlayPosition)rng.Next(4), rng.Next(64, 141), rng.Next(16, 40), slot, tip, screen, centerBelow: true);
            if (r is RectI p) AssertClear(p, slot, tip, screen);
        }
    }

    [Fact]
    public void LeftOfSlot_Anchor()
    {
        var r = OverlayPlacement.Place(OverlayPosition.LeftOfSlot, W, H, Slot, HighTip, Screen)!.Value;
        Assert.Equal(new RectI(280 - OverlayPlacement.Margin - W, 364, W, H), r);
        AssertClear(r, Slot, HighTip, Screen);
    }

    [Fact]
    public void RightOfSlot_Anchor()
    {
        var r = OverlayPlacement.Place(OverlayPosition.RightOfSlot, W, H, Slot, HighTip, Screen)!.Value;
        Assert.Equal(new RectI(280 + 89 + OverlayPlacement.Margin, 364, W, H), r);
        AssertClear(r, Slot, HighTip, Screen);
    }

    [Fact]
    public void ScreenTopLeft_Anchor()
    {
        var slot = new RectI(900, 500, 89, 171);
        var tip = new RectI(800, 376, 300, 120);
        var r = OverlayPlacement.Place(OverlayPosition.ScreenTopLeft, W, H, slot, tip, Screen)!.Value;
        Assert.Equal(new RectI(0, 0, W, H), r);
        AssertClear(r, slot, tip, Screen);
    }

    [Fact]
    public void ScreenTopLeft_ThatHitsTheTooltip_FallsBackToTheOtherAnchors()
    {
        var slot = new RectI(60, 140, 89, 171);
        var tip = new RectI(0, 0, 300, 120);                 // covers the top-left corner
        var r = OverlayPlacement.Place(OverlayPosition.ScreenTopLeft, W, H, slot, tip, Screen)!.Value;
        Assert.Equal(new RectI(60, 140 + 171 + OverlayPlacement.Margin, W, H), r);
        AssertClear(r, slot, tip, Screen);
    }

    [Fact]
    public void Collision_FallsBackToNextAnchor()
    {
        // Slot at the bottom of the screen: nothing fits below, so Left is used.
        var slot = new RectI(280, 1080 - 171, 89, 171);
        var tip = new RectI(174, 1080 - 171 - 140, 300, 120);
        var r = OverlayPlacement.Place(OverlayPosition.BelowSlot, W, H, slot, tip, Screen)!.Value;
        Assert.Equal(280 - OverlayPlacement.Margin - W, r.X);
        AssertClear(r, slot, tip, Screen);
    }

    [Fact]
    public void Collision_PreferredAnchorOverlappingTooltip_IsSkipped()
    {
        // A tooltip band to the right of the slot blocks RightOfSlot; the badge goes below instead.
        var tip = new RectI(280 + 89, 364, 300, 120);
        var r = OverlayPlacement.Place(OverlayPosition.RightOfSlot, W, H, Slot, tip, Screen)!.Value;
        Assert.Equal(OverlayPlacement.Margin + 364 + 171, r.Y);
        AssertClear(r, Slot, tip, Screen);
    }

    [Fact]
    public void ScreenClamping_KeepsBadgeOnScreen()
    {
        var slot = new RectI(1920 - 50, 100, 50, 171);       // slot hugging the right edge
        var tip = new RectI(1920 - 300, 0, 300, 96);
        var r = OverlayPlacement.Place(OverlayPosition.BelowSlot, W, H, slot, tip, Screen)!.Value;
        Assert.Equal(1920 - W, r.X);
        AssertClear(r, slot, tip, Screen);
    }

    [Fact]
    public void NothingFits_ReturnsNull()
    {
        var screen = new RectI(0, 0, 200, 100);
        var slot = new RectI(50, 10, 100, 80);
        var tip = new RectI(0, 0, 200, 100);
        Assert.Null(OverlayPlacement.Place(OverlayPosition.BelowSlot, W, H, slot, tip, screen));
    }

    [Fact]
    public void NoSlot_OnlyScreenTopLeft()
    {
        var r = OverlayPlacement.Place(OverlayPosition.BelowSlot, W, H, null, null, Screen)!.Value;
        Assert.Equal(new RectI(0, 0, W, H), r);
    }

    [Fact]
    public void Never_Intersects_ForManyLayouts()
    {
        var rng = new Random(12345);
        int placed = 0;
        for (int i = 0; i < 20000; i++)
        {
            var screen = new RectI(rng.Next(-300, 300), rng.Next(-200, 200), rng.Next(300, 2600), rng.Next(200, 1500));
            var slot = new RectI(screen.X + rng.Next(-20, screen.W), screen.Y + rng.Next(-20, screen.H), rng.Next(20, 150), rng.Next(20, 250));
            RectI? tip = rng.Next(4) == 0 ? null : new RectI(slot.X + rng.Next(-250, 100), slot.Y + rng.Next(-250, 100), rng.Next(50, 400), rng.Next(30, 200));
            var pos = (OverlayPosition)rng.Next(4);
            int w = rng.Next(40, 200), h = rng.Next(10, 60);
            var r = OverlayPlacement.Place(pos, w, h, slot, tip, screen);
            if (r is RectI p)
            {
                placed++;
                AssertClear(p, slot, tip, screen);
            }
        }
        Assert.True(placed > 10000);
    }

    [Fact]
    public void Instruction_BeforeSlotKnown_IsCursorRelativeAndAvoidsKnownRegions()
    {
        var cursor = (X: 500, Y: 400);
        var r = OverlayPlacement.PlaceInstruction(OverlayPosition.BelowSlot, 380, 150, null, null, cursor, false, Screen)!.Value;
        Assert.Equal(new RectI(500 - 380 - 30, 400 - 150 - 30, 380, 150), r);

        // A previous profile's regions sit where the panel would go: it moves elsewhere.
        var oldSlot = new RectI(100, 200, 90, 170);
        var oldTip = new RectI(50, 60, 300, 120);
        var r2 = OverlayPlacement.PlaceInstruction(OverlayPosition.BelowSlot, 380, 150, oldSlot, oldTip, cursor, false, Screen)!.Value;
        AssertClear(r2, oldSlot, oldTip, Screen);
    }

    [Fact]
    public void Instruction_WithKnownSlot_UsesBadgeAnchorsThenCorners()
    {
        var r = OverlayPlacement.PlaceInstruction(OverlayPosition.BelowSlot, 380, 150, Slot, Tip, (0, 0), true, Screen)!.Value;
        Assert.Equal(new RectI(280, 364 + 171 + OverlayPlacement.Margin, 380, 150), r);
        AssertClear(r, Slot, Tip, Screen);

        // Too wide for any side anchor: falls to a screen corner, still clear.
        var slot = new RectI(900, 400, 89, 171);
        var tip = new RectI(800, 276, 300, 120);
        var r2 = OverlayPlacement.PlaceInstruction(OverlayPosition.BelowSlot, 900, 1000, slot, tip, (0, 0), true, Screen);
        if (r2 is RectI q) AssertClear(q, slot, tip, Screen);
    }
}
