using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Core.Imaging;

namespace AltGuard.Tests;

public class AnchorMatcherTests
{
    private static PixelBuffer Flat(int w, int h, byte v)
    {
        var b = new PixelBuffer(w, h);
        for (int i = 0; i < b.Bgra.Length; i++) b.Bgra[i] = i % 4 == 3 ? (byte)255 : v;
        return b;
    }

    /// <summary>Envelope 100..100 over a 10x10 anchor; the first <paramref name="bad"/> pixels are set to <paramref name="badValue"/> in the green channel.</summary>
    private static AnchorState Classify(int bad, double margin = 4, byte badValue = 200)
    {
        var m = new AnchorMatcher(Flat(10, 10, 100), Flat(10, 10, 100), margin);
        var f = Flat(10, 10, 100);
        for (int p = 0; p < bad; p++) f.Bgra[p * 4 + 1] = badValue;
        return m.Classify(f);
    }

    [Theory]
    [InlineData(0, AnchorState.Present)]
    [InlineData(10, AnchorState.Present)]     // exactly 90 % inside
    [InlineData(11, AnchorState.Ambiguous)]   // 89 %
    [InlineData(30, AnchorState.Ambiguous)]
    [InlineData(49, AnchorState.Ambiguous)]   // 51 %
    [InlineData(50, AnchorState.Absent)]      // exactly 50 %
    [InlineData(100, AnchorState.Absent)]
    public void Thresholds(int badPixels, AnchorState expected) => Assert.Equal(expected, Classify(badPixels));

    [Fact]
    public void Margin_WidensTheEnvelope()
    {
        Assert.Equal(AnchorState.Present, Classify(100, margin: 4, badValue: 104));
        Assert.Equal(AnchorState.Absent, Classify(100, margin: 4, badValue: 105));
        Assert.Equal(AnchorState.Absent, Classify(100, margin: 0, badValue: 101));
    }

    [Fact]
    public void WrongSize_IsAmbiguous_NeverAbsent()
    {
        var m = new AnchorMatcher(Flat(10, 10, 100), Flat(10, 10, 100), 4);
        Assert.Equal(AnchorState.Ambiguous, m.Classify(Flat(9, 10, 0)));
    }

    [Fact]
    public void ProfileBuildsMatcher_OnlyWithMatchingEnvelope()
    {
        var acc = new SampleAccumulator();
        acc.Add(Flat(6, 5, 50));
        acc.Add(Flat(6, 5, 70));
        acc.Build(out var mean, out var min, out var max);
        var p = new CalibrationProfile { AnchorRect = new RectI(10, 20, 6, 5), AnchorSample = SampleData.FromEnvelope(mean, min, max) };
        Assert.True(p.HasAnchor());
        var matcher = p.BuildAnchorMatcher(4)!;
        Assert.Equal(AnchorState.Present, matcher.Classify(Flat(6, 5, 60)));
        Assert.Equal(AnchorState.Absent, matcher.Classify(Flat(6, 5, 0)));
        p.AnchorRect = new RectI(10, 20, 7, 5);
        Assert.False(p.HasAnchor());
        p.AnchorRect = null;
        Assert.False(p.HasAnchor());
    }
}

public class PauseGateTests
{
    private static void P(ClickGate g, double t, SlotClass s, AnchorState a, double? capStart = null)
        => g.OnFrame(new FrameObservation(t, s, 1.0, false, 0, true, false, double.NaN, a, capStart ?? t));

    private static GateOptions Opts(bool pause = true) => new()
    {
        TooltipSettleMs = 80, TooltipStableFrames = 3, PauseEnabled = pause, PauseDelayMs = 500, PauseHoverSettleMs = 100,
    };

    private static ClickGate Armed(bool pause = true)
    {
        var g = new ClickGate { Options = Opts(pause) };
        g.Arm(0);
        return g;
    }

    private static ClickGate OpenGate(bool pause = true)
    {
        var g = Armed(pause);
        P(g, 5, SlotClass.Dim, AnchorState.NotCaptured);
        P(g, 10, SlotClass.Dim, AnchorState.NotCaptured);
        Assert.Equal(GateState.Open, g.State);
        return g;
    }

    /// <summary>Unknown slot + absent anchor frames every 10 ms from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static void Closed(ClickGate g, double from, double to)
    {
        for (double t = from; t <= to; t += 10) P(g, t, SlotClass.Unknown, AnchorState.Absent);
    }

    private static ClickGate PausedGate()
    {
        var g = OpenGate();
        Closed(g, 20, 520);
        Assert.Equal(GateState.Paused, g.State);
        return g;
    }

    [Fact]
    public void Pauses_OnlyAfterDelayOfUnknownAndAbsent()
    {
        var g = OpenGate();
        var log = new List<GateTransition>();
        g.Transitioned += tr => log.Add(tr);
        Closed(g, 20, 510);
        Assert.Equal(GateState.Arming, g.State); // Open -> Arming on the first Unknown frame; the pause run began at 20
        P(g, 519, SlotClass.Unknown, AnchorState.Absent);
        Assert.Equal(GateState.Arming, g.State);
        P(g, 520, SlotClass.Unknown, AnchorState.Absent);
        Assert.Equal(GateState.Paused, g.State);
        Assert.Contains(log, tr => tr.To == GateState.Paused && tr.Reason == "window closed");
        Assert.Equal("PAUSED - window closed", g.StatusText);
        Assert.False(g.IsIdle);
    }

    [Fact]
    public void NotPaused_WithoutAnchorConfigured_OrDisabled()
    {
        var g = OpenGate(pause: false);
        Closed(g, 20, 5000);
        Assert.Equal(GateState.Arming, g.State);
    }

    [Theory]
    [InlineData(AnchorState.Present)]
    [InlineData(AnchorState.Ambiguous)]
    [InlineData(AnchorState.NotCaptured)]
    public void NotPaused_WhenAnchorNotClearlyAbsent(AnchorState a)
    {
        var g = OpenGate();
        for (double t = 20; t <= 3000; t += 10) P(g, t, SlotClass.Unknown, a);
        Assert.NotEqual(GateState.Paused, g.State);
    }

    [Fact]
    public void AnyOtherFrame_RestartsTheRun()
    {
        var g = Armed();
        Closed(g, 10, 400);
        P(g, 410, SlotClass.Unknown, AnchorState.Ambiguous);
        Closed(g, 420, 900);
        Assert.Equal(GateState.Arming, g.State);
        P(g, 910, SlotClass.Unknown, AnchorState.Absent);
        P(g, 920, SlotClass.Unknown, AnchorState.NotCaptured);
        Closed(g, 930, 1420);
        Assert.Equal(GateState.Arming, g.State);
        P(g, 1430, SlotClass.Unknown, AnchorState.Absent);
        Assert.Equal(GateState.Paused, g.State);
    }

    [Fact]
    public void ReadableSlot_RestartsTheRun()
    {
        var g = Armed();
        Closed(g, 10, 400);
        P(g, 410, SlotClass.Dim, AnchorState.Absent);
        Closed(g, 420, 900);
        Assert.NotEqual(GateState.Paused, g.State);
    }

    [Fact]
    public void WaitingDoesNotPause_ButTheFaultItReachesDoes()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        Assert.Equal(GateState.Waiting, g.State);
        P(g, 25, SlotClass.Unknown, AnchorState.Absent);
        Assert.Equal(GateState.Fault, g.State); // Waiting + Unknown faults first, never pauses
        Closed(g, 35, 500);
        Assert.Equal(GateState.Fault, g.State);
        Closed(g, 510, 540);
        Assert.Equal(GateState.Paused, g.State); // run started in Fault at 35
    }

    [Fact]
    public void Settling_DoesNotPause()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        P(g, 40, SlotClass.Lit, AnchorState.NotCaptured);
        Assert.Equal(GateState.Settling, g.State);
        P(g, 50, SlotClass.Unknown, AnchorState.Absent);
        Assert.Equal(GateState.Fault, g.State);
    }

    [Fact]
    public void SlowClickResolution_NeverCountsTowardsPause()
    {
        // Frames while a click is being resolved reset the run: Waiting with a readable slot and absent anchor.
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        for (double t = 30; t <= 1000; t += 10) P(g, t, SlotClass.Dim, AnchorState.Absent);
        Assert.NotEqual(GateState.Paused, g.State);
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("released")]
    [InlineData("fault")]
    public void PausesFrom_LockedReleasedFault(string from)
    {
        var g = Armed();
        switch (from)
        {
            case "locked":
                P(g, 10, SlotClass.Lit, AnchorState.NotCaptured);
                P(g, 300, SlotClass.Lit, AnchorState.NotCaptured);
                Assert.Equal(GateState.Locked, g.State);
                break;
            case "released":
                P(g, 10, SlotClass.Lit, AnchorState.NotCaptured);
                P(g, 300, SlotClass.Lit, AnchorState.NotCaptured);
                g.Unlock(310);
                Assert.Equal(GateState.Released, g.State);
                break;
            default:
                g.ForceFault(5, FaultReason.Unreadable, "test");
                Assert.Equal(GateState.Fault, g.State);
                break;
        }
        Closed(g, 400, 900);
        Assert.Equal(GateState.Paused, g.State);
    }

    [Fact]
    public void PausesFromOpen_WhenSlotUnknownAndAnchorAbsent()
    {
        var g = OpenGate();
        // First Unknown frame takes Open to Arming (idle); the run continues there.
        Closed(g, 20, 600);
        Assert.Equal(GateState.Paused, g.State);
    }

    [Fact]
    public void Resumes_ToArming_OnOneReadableSlotFrame_ThenNormalRulesApply()
    {
        var g = PausedGate();
        Assert.False(g.TryPassClick(530));
        P(g, 600, SlotClass.Dim, AnchorState.NotCaptured);
        Assert.Equal(GateState.Arming, g.State);
        P(g, 610, SlotClass.Dim, AnchorState.NotCaptured);
        P(g, 620, SlotClass.Dim, AnchorState.NotCaptured);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void LitAfterResume_Locks()
    {
        var g = PausedGate();
        P(g, 600, SlotClass.Lit, AnchorState.NotCaptured);
        Assert.Equal(GateState.Arming, g.State);
        P(g, 700, SlotClass.Lit, AnchorState.NotCaptured);
        Assert.Equal(GateState.Arming, g.State);
        P(g, 960, SlotClass.Lit, AnchorState.NotCaptured);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void Resumes_OnAnchorBack_ForConfirmFramesConsecutiveFrames()
    {
        var g = PausedGate();
        P(g, 600, SlotClass.Unknown, AnchorState.Present);
        Assert.Equal(GateState.Paused, g.State);
        P(g, 610, SlotClass.Unknown, AnchorState.Absent); // breaks the run
        P(g, 620, SlotClass.Unknown, AnchorState.Present);
        Assert.Equal(GateState.Paused, g.State);
        P(g, 630, SlotClass.Unknown, AnchorState.Ambiguous); // Ambiguous counts like Present
        Assert.Equal(GateState.Arming, g.State);
        // Back in Arming with an unreadable slot: idle, still blocking.
        Assert.True(g.IsIdle);
        Assert.False(g.TryPassClick(640));
    }

    [Fact]
    public void Resume_DoesNotCarryUnlockedFromFault()
    {
        var g = Armed();
        g.ForceFault(5, FaultReason.Unreadable, "x");
        g.Unlock(10); // unlockedFromFault = true, Arming
        Closed(g, 20, 520);
        Assert.Equal(GateState.Paused, g.State);
        P(g, 600, SlotClass.Lit, AnchorState.NotCaptured);
        P(g, 700, SlotClass.Lit, AnchorState.NotCaptured);
        P(g, 960, SlotClass.Lit, AnchorState.NotCaptured);
        Assert.Equal(GateState.Locked, g.State); // not Released
    }

    [Fact]
    public void Paused_UnlockDoesNothing_DisarmWorks_ConfirmTimeTracked()
    {
        var g = PausedGate();
        Assert.Equal(double.NegativeInfinity, g.PausedConfirmSlotCaptureMs);
        P(g, 540, SlotClass.Unknown, AnchorState.Absent, capStart: 538);
        Assert.Equal(538, g.PausedConfirmSlotCaptureMs);
        P(g, 550, SlotClass.Unknown, AnchorState.Present, capStart: 548); // anchor present: the window may be coming back
        Assert.Equal(double.NegativeInfinity, g.PausedConfirmSlotCaptureMs);
        g.Unlock(560);
        Assert.Equal(GateState.Paused, g.State);
        g.Disarm(570);
        Assert.Equal(GateState.Disarmed, g.State);
    }

    [Fact]
    public void Paused_TryPassClick_Swallows_AndCountersWork()
    {
        var g = PausedGate();
        long before = g.SwallowedClicks;
        Assert.False(g.TryPassClick(600));
        Assert.Equal(before + 1, g.SwallowedClicks);
        g.CountSwallowed();
        g.CountPausedPass();
        Assert.Equal(before + 2, g.SwallowedClicks);
        Assert.Equal(1, g.PausedPassedClicks);
    }
}

public class PausedClickPolicyTests
{
    // Slot 40x40 at (1000,500): the zone is the slot inflated by 80 on every side: x [920,1120), y [420,620).
    private static PausedClickPolicy Policy()
    {
        var p = new PausedClickPolicy();
        p.SetSlot(new RectI(1000, 500, 40, 40));
        return p;
    }

    [Fact]
    public void Zone_IsSlotInflatedByHalfTheSmallerSide()
    {
        var z = PausedClickPolicy.ZoneFor(new RectI(1000, 500, 40, 60))!.Value;
        Assert.Equal(new RectI(980, 480, 80, 100), z);
        Assert.Equal(new RectI(-8, -8, 26, 26), PausedClickPolicy.ZoneFor(new RectI(0, 0, 10, 10))!.Value); // at least 8 px
        Assert.Null(PausedClickPolicy.ZoneFor(null));
    }

    [Fact]
    public void OutsideZone_Passes()
    {
        var p = Policy();
        p.OnMove(100, 100, 1000);
        Assert.True(p.ShouldPass(100, 100, 1010, double.NegativeInfinity, 100));
        Assert.False(p.InZone(979, 500));
        Assert.True(p.InZone(980, 500));
        Assert.True(p.InZone(1059, 559));
        Assert.False(p.InZone(1060, 500));
    }

    [Fact]
    public void InsideZone_Swallowed_WhenCursorMovedRecently()
    {
        var p = Policy();
        p.OnMove(1010, 510, 1000);
        // Confirming frame started before move + settle (1100): swallowed.
        Assert.False(p.ShouldPass(1010, 510, 1120, 1050, 100));
        Assert.False(p.ShouldPass(1010, 510, 1120, 1099.9, 100));
        Assert.False(p.ShouldPass(1010, 510, 1120, double.NegativeInfinity, 100));
        Assert.False(p.ShouldPass(1010, 510, 1120, double.NaN, 100));
    }

    [Fact]
    public void InsideZone_Passes_AfterConfirmingFrameCapturedLateEnough()
    {
        var p = Policy();
        p.OnMove(1010, 510, 1000);
        Assert.True(p.ShouldPass(1010, 510, 1200, 1100, 100));
        Assert.False(p.ShouldPass(1010, 510, 1300, 1250, 100)); // a passed click restarts the wait (it may change the screen)
        Assert.True(p.ShouldPass(1010, 510, 1350, 1300, 100));
        p.OnMove(1020, 515, 1400); // moving again restarts the wait
        Assert.False(p.ShouldPass(1020, 515, 1420, 1250, 100));
        Assert.True(p.ShouldPass(1020, 515, 1600, 1500, 100));
    }

    [Fact]
    public void CursorJumpedIntoZoneWithoutMove_ClickTimeCounts()
    {
        var p = Policy();
        p.OnMove(100, 100, 1000); // tracked, last seen outside
        Assert.False(p.ShouldPass(1010, 510, 1200, 1190, 100)); // arrival = click time 1200
        Assert.False(p.ShouldPass(1010, 510, 1250, 1190, 100));
        Assert.True(p.ShouldPass(1010, 510, 1400, 1300, 100));
    }

    [Fact]
    public void NoMoveRecordedAtAll_ClickTimeCounts_AndResetForgets()
    {
        var p = Policy();
        Assert.False(p.ShouldPass(1010, 510, 1200, 1190, 100));
        Assert.True(p.ShouldPass(1010, 510, 1400, 1300, 100));
        p.Reset();
        Assert.False(p.ShouldPass(1010, 510, 1500, 1450, 100));
    }

    [Fact]
    public void UnknownSlot_EveryClickIsInsideTheZone()
    {
        var p = new PausedClickPolicy();
        Assert.True(p.InZone(5, 5));
        Assert.False(p.ShouldPass(5, 5, 100, double.NegativeInfinity, 100));
    }

    [Fact]
    public void Decide_PureRule()
    {
        Assert.True(PausedClickPolicy.Decide(false, double.NegativeInfinity, 1000, 100));
        Assert.False(PausedClickPolicy.Decide(true, 1099, 1000, 100));
        Assert.True(PausedClickPolicy.Decide(true, 1100, 1000, 100));
        Assert.False(PausedClickPolicy.Decide(true, double.NaN, 1000, 100));
    }
}

public class AnchorConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "altguard-anchor-" + Guid.NewGuid().ToString("N"));

    public AnchorConfigTests() { Directory.CreateDirectory(_dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public void Anchor_And_PauseSettings_RoundTrip()
    {
        var acc = new SampleAccumulator();
        var b = new PixelBuffer(8, 4);
        for (int i = 0; i < b.Bgra.Length; i++) b.Bgra[i] = (byte)(i * 7);
        acc.Add(b);
        acc.Build(out var mean, out var min, out var max);

        var cfg = ConfigStore.Defaults();
        var p = cfg.Profiles[0];
        p.AnchorRect = new RectI(5, 6, 8, 4);
        p.AnchorSample = SampleData.FromEnvelope(mean, min, max);
        cfg.Settings.PauseWhenWindowClosed = false;
        cfg.Settings.PauseDelayMs = 700;
        cfg.Settings.PauseHoverSettleMs = 150;
        string path = Path.Combine(_dir, "c.json");
        ConfigStore.Save(path, cfg);

        var back = ConfigStore.Load(path);
        var q = back.Profiles[0];
        Assert.Equal(new RectI(5, 6, 8, 4), q.AnchorRect);
        Assert.True(q.HasAnchor());
        Assert.Equal(p.AnchorSample!.MinBase64, q.AnchorSample!.MinBase64);
        Assert.Equal(p.AnchorSample.MaxBase64, q.AnchorSample.MaxBase64);
        Assert.False(back.Settings.PauseWhenWindowClosed);
        Assert.Equal(700, back.Settings.PauseDelayMs);
        Assert.Equal(150, back.Settings.PauseHoverSettleMs);
        Assert.True(q.Clone().HasAnchor());
        Assert.Equal(5, ConfigStore.CurrentVersion);
    }

    [Fact]
    public void OldConfig_LoadsWithoutAnchor_AndPauseDefaults()
    {
        string path = Path.Combine(_dir, "v4.json");
        File.WriteAllText(path, "{\"version\":4,\"settings\":{},\"profiles\":[{\"name\":\"Default\"}]}");
        var cfg = ConfigStore.Load(path);
        Assert.Equal(ConfigStore.CurrentVersion, cfg.Version);
        Assert.Null(cfg.Profiles[0].AnchorRect);
        Assert.False(cfg.Profiles[0].HasAnchor());
        Assert.True(cfg.Settings.PauseWhenWindowClosed);
        Assert.Equal(500, cfg.Settings.PauseDelayMs);
        Assert.Equal(100, cfg.Settings.PauseHoverSettleMs);
    }
}
