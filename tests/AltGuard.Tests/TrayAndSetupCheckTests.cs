using AltGuard.Core.Calibration;
using AltGuard.Core.Config;
using AltGuard.Core.Overlay;

namespace AltGuard.Tests;

public class TrayAndSetupCheckTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "altguard-test-" + Guid.NewGuid().ToString("N"));

    public TrayAndSetupCheckTests() { Directory.CreateDirectory(_dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static readonly ScreenInfo Fhd = new(1920, 1080, 96);
    private static readonly ScreenInfo Qhd = new(2560, 1440, 96);

    private static CalibrationProfile Prof(string name, ScreenInfo? screen, bool calibrated = true)
    {
        var p = new CalibrationProfile { Name = name };
        if (calibrated)
        {
            p.SlotRect = new RectI(10, 10, 60, 60);
            p.LitSample = new SampleData { Width = 1, Height = 1, BgraBase64 = "AAAAAA==" };
            p.DimSample = new SampleData { Width = 1, Height = 1, BgraBase64 = "AAAAAA==" };
        }
        if (screen is { } s) ProfileMatcher.Stamp(p, s);
        return p;
    }

    [Fact]
    public void Check_SameScreen_IsOk()
    {
        var r = ProfileMatcher.Check(new[] { Prof("A", Fhd) }, "A", Fhd);
        Assert.Equal(ProfileCheckKind.Ok, r.Kind);
    }

    [Fact]
    public void Check_UnrecordedActive_IsUnrecorded()
    {
        var r = ProfileMatcher.Check(new[] { Prof("A", null) }, "A", Fhd);
        Assert.Equal(ProfileCheckKind.Unrecorded, r.Kind);
    }

    [Fact]
    public void Check_UnknownActiveName_IsOk()
    {
        Assert.Equal(ProfileCheckKind.Ok, ProfileMatcher.Check(new[] { Prof("A", Fhd) }, "Z", Qhd).Kind);
    }

    [Fact]
    public void Check_Different_PicksFirstMatchingCalibratedProfile()
    {
        var list = new[] { Prof("A", Fhd), Prof("B", Qhd, calibrated: false), Prof("C", Qhd), Prof("D", Qhd) };
        var r = ProfileMatcher.Check(list, "A", Qhd);
        Assert.Equal(ProfileCheckKind.Switch, r.Kind);
        Assert.Equal("C", r.SwitchTo);
        Assert.Equal(Fhd, r.Recorded);
    }

    [Fact]
    public void Check_NoMatch_IsMismatchWithRecordedScreen()
    {
        var list = new[] { Prof("A", Fhd), Prof("B", Fhd), Prof("C", null) };
        var r = ProfileMatcher.Check(list, "A", Qhd);
        Assert.Equal(ProfileCheckKind.Mismatch, r.Kind);
        Assert.Null(r.SwitchTo);
        Assert.Equal(Fhd, r.Recorded);
    }

    [Fact]
    public void Check_DpiDifferenceCountsAsMismatch()
    {
        var r = ProfileMatcher.Check(new[] { Prof("A", Fhd) }, "A", Fhd with { Dpi = 120 });
        Assert.Equal(ProfileCheckKind.Mismatch, r.Kind);
    }

    [Fact]
    public void ChangeText_FormatsResolutionAndDpi()
    {
        Assert.Equal("1920x1080 → 2560x1440", ProfileMatcher.ChangeText(Fhd, Qhd));
        Assert.Equal("1920x1080 @100% → 1920x1080 @125%", ProfileMatcher.ChangeText(Fhd, Fhd with { Dpi = 120 }));
    }

    [Fact]
    public void Stamp_FillsAllThreeFields()
    {
        var p = Prof("A", null);
        Assert.False(ProfileMatcher.HasRecorded(p));
        ProfileMatcher.Stamp(p, Qhd);
        Assert.True(ProfileMatcher.HasRecorded(p));
        Assert.Equal(Qhd, ProfileMatcher.RecordedOf(p));
    }

    [Fact]
    public void ConfigStore_RoundTripsScreenFieldsAndWindowSettings()
    {
        string path = Path.Combine(_dir, "cfg.json");
        var cfg = ConfigStore.Defaults();
        ProfileMatcher.Stamp(cfg.Profiles[0], new ScreenInfo(2560, 1440, 144));
        cfg.Settings.WindowBounds = new RectI(10, 20, 900, 700);
        cfg.Settings.WindowMaximized = true;
        cfg.Settings.TrayHintShown = true;
        cfg.Settings.CloseToTray = false;
        cfg.Settings.StartMinimized = true;
        cfg.Settings.ArmOnLaunch = true;
        cfg.Settings.HotkeyPresets = "Ctrl+Shift+P";
        ConfigStore.Save(path, cfg);
        var back = ConfigStore.Load(path);
        Assert.Equal(new ScreenInfo(2560, 1440, 144), ProfileMatcher.RecordedOf(back.Profiles[0]));
        Assert.Equal(new RectI(10, 20, 900, 700), back.Settings.WindowBounds);
        Assert.True(back.Settings.WindowMaximized);
        Assert.True(back.Settings.TrayHintShown);
        Assert.False(back.Settings.CloseToTray);
        Assert.True(back.Settings.StartMinimized);
        Assert.True(back.Settings.ArmOnLaunch);
        Assert.Equal("Ctrl+Shift+P", back.Settings.HotkeyPresets);
    }

    [Fact]
    public void Settings_Defaults()
    {
        var s = new Settings();
        Assert.True(s.CloseToTray);
        Assert.False(s.StartMinimized);
        Assert.False(s.ArmOnLaunch);
        Assert.Null(s.WindowBounds);
        Assert.False(s.TrayHintShown);
        Assert.Equal("Shift+R", s.HotkeyPresets);
        Assert.True(HotkeySpec.TryParse(s.HotkeyPresets, out _, out _));
    }

    [Fact]
    public void Profile_CloneKeepsScreenFields()
    {
        var p = Prof("A", Qhd);
        var c = p.Clone();
        Assert.Equal(ProfileMatcher.RecordedOf(p), ProfileMatcher.RecordedOf(c));
    }

    [Fact]
    public void WindowBounds_RestorableOnlyWhenOnAScreen()
    {
        var areas = new[] { new RectI(0, 0, 1920, 1040) };
        Assert.True(WindowBoundsRules.IsRestorable(new RectI(100, 100, 900, 700), areas));
        Assert.True(WindowBoundsRules.IsRestorable(new RectI(1800, 900, 900, 700), areas));
        Assert.False(WindowBoundsRules.IsRestorable(new RectI(2500, 100, 900, 700), areas));
        Assert.False(WindowBoundsRules.IsRestorable(new RectI(1900, 1030, 900, 700), areas));
        Assert.False(WindowBoundsRules.IsRestorable(null, areas));
        Assert.False(WindowBoundsRules.IsRestorable(new RectI(0, 0, 0, 0), areas));
    }

    private static readonly RectI Screen1 = new(0, 0, 1920, 1040);

    [Fact]
    public void PlacePopup_PrefersBelowRightOfCursor()
    {
        var r = OverlayPlacement.PlacePopup(200, 300, (500, 400), new RectI(1000, 500, 60, 60), new RectI(900, 380, 300, 120), Screen1);
        Assert.Equal(new RectI(516, 416, 200, 300), r);
    }

    [Fact]
    public void PlacePopup_NeverIntersectsInflatedSlotOrTooltip()
    {
        var slot = new RectI(500, 400, 60, 60);
        var tip = new RectI(400, 270, 300, 120);
        for (int cx = 0; cx < 1920; cx += 97)
            for (int cy = 0; cy < 1040; cy += 83)
            {
                var r = OverlayPlacement.PlacePopup(240, 320, (cx, cy), slot, tip, Screen1);
                if (r is not RectI p) continue;
                Assert.False(OverlayPlacement.Intersects(p, OverlayPlacement.Grow(slot, 8)));
                Assert.False(OverlayPlacement.Intersects(p, OverlayPlacement.Grow(tip, 8)));
                Assert.True(p.X >= 0 && p.Y >= 0 && p.X + p.W <= 1920 && p.Y + p.H <= 1040);
            }
    }

    [Fact]
    public void PlacePopup_CursorOnSlot_MovesAway()
    {
        var slot = new RectI(500, 400, 60, 60);
        var r = OverlayPlacement.PlacePopup(240, 320, (530, 430), slot, null, Screen1);
        Assert.NotNull(r);
        Assert.False(OverlayPlacement.Intersects(r!.Value, OverlayPlacement.Grow(slot, 8)));
    }

    [Fact]
    public void PlacePopup_TightScreen_StillAvoidsSlot()
    {
        var screen = new RectI(0, 0, 400, 300);
        var slot = new RectI(250, 150, 60, 60);
        var r = OverlayPlacement.PlacePopup(200, 140, (300, 200), slot, null, screen);
        Assert.NotNull(r);
        Assert.False(OverlayPlacement.Intersects(r!.Value, OverlayPlacement.Grow(slot, 8)));
    }

    [Fact]
    public void PlacePopup_NullWhenTooBig()
    {
        Assert.Null(OverlayPlacement.PlacePopup(500, 500, (10, 10), null, null, new RectI(0, 0, 400, 300)));
    }
}
