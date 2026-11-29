using AltGuard.Core.Calibration;
using AltGuard.Core.Config;

namespace AltGuard.Tests;

public class TooltipBandTests
{
    private static readonly RectI Screen = new(0, 0, 1920, 1080);

    [Fact]
    public void Above_IsCentredOnSlot_AndEndsFourPxAboveIt()
    {
        var slot = new RectI(800, 500, 80, 160);
        var b = SetupWizard.TooltipBandFor(slot, Screen);
        Assert.Equal(new RectI(690, 376, 300, 120), b);
    }

    [Fact]
    public void Above_IsClampedToScreenSides()
    {
        var b = SetupWizard.TooltipBandFor(new RectI(20, 500, 80, 160), Screen);
        Assert.Equal(0, b.X);
        Assert.Equal(210, RectOps.Right(b)); // centre 60: 60-150 clamps to 0, right edge 60+150
    }

    [Fact]
    public void ItemAtScreenTop_UsesRightSide()
    {
        var slot = new RectI(800, 20, 80, 160);
        var b = SetupWizard.TooltipBandFor(slot, Screen);
        Assert.Equal(new RectI(884, 20, 300, 120), b);
    }

    [Fact]
    public void ItemAtScreenTopAndRightEdge_UsesLeftSide()
    {
        var slot = new RectI(1850, 10, 60, 160);
        var b = SetupWizard.TooltipBandFor(slot, Screen);
        Assert.Equal(new RectI(1546, 10, 300, 120), b);
    }

    [Fact]
    public void RightSideIsClampedToScreenBottom()
    {
        var small = new RectI(0, 0, 1800, 150);
        var b = SetupWizard.TooltipBandFor(new RectI(1000, 20, 60, 80), small);
        Assert.Equal(1064, b.X);
        Assert.Equal(300, b.W);
        Assert.Equal(20, b.Y);
        Assert.Equal(120, b.H);
    }

    [Fact]
    public void RightSideIsClampedToScreenEdge_ButStillWideEnough()
    {
        var b = SetupWizard.TooltipBandFor(new RectI(1500, 10, 60, 80), Screen);
        Assert.Equal(1564, b.X);
        Assert.Equal(300, b.W);
        var c = SetupWizard.TooltipBandFor(new RectI(1700, 10, 60, 80), new RectI(0, 0, 1920, 1080));
        Assert.Equal(1764, c.X);
        Assert.Equal(156, c.W); // clamped to 1920 but >= 100 wide
    }

    [Fact]
    public void EnsureTooltipRect_FillsOnlyWhenMissing()
    {
        var p = new CalibrationProfile { SlotRect = new RectI(800, 500, 80, 160) };
        Assert.True(p.EnsureTooltipRect(Screen));
        Assert.Equal(new RectI(690, 376, 300, 120), p.TooltipRect);
        var manual = new RectI(1, 2, 3, 4);
        p.TooltipRect = manual;
        Assert.False(p.EnsureTooltipRect(Screen));
        Assert.Equal(manual, p.TooltipRect);
        Assert.False(new CalibrationProfile().EnsureTooltipRect(Screen));
    }

    [Fact]
    public void Inflate_ClampsToBounds()
    {
        var r = RectOps.Inflate(new RectI(10, 10, 50, 50), 60, Screen);
        Assert.Equal(new RectI(0, 0, 120, 120), r);
    }
}
