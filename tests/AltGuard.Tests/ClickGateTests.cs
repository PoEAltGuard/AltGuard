using AltGuard.Core.Gate;
using AltGuard.Core.Imaging;

namespace AltGuard.Tests;

public class ClickGateTests
{
    /// <summary>tip = confirmed tooltip change; stable = tooltip unchanged versus the previous frame; hasTip = tooltip region configured.</summary>
    private static void F(ClickGate g, double t, SlotClass s, bool tip = false, bool stable = true, bool hasTip = false, double start = double.NaN)
        => g.OnFrame(new FrameObservation(t, s, 1.0, tip, tip ? 10 : 0, stable, hasTip || tip, start));

    /// <summary>Arms and opens the gate; last frame at t=10.</summary>
    private static ClickGate OpenGate(GateOptions? o = null)
    {
        var g = new ClickGate();
        // Rule tests use fixed values (80 ms floor, 3 stable frames) so they don't depend on the tuned defaults.
        g.Options = o ?? new GateOptions { TooltipSettleMs = 80, TooltipStableFrames = 3 };
        g.Arm(0);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 5, SlotClass.Dim);
        F(g, 10, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
        return g;
    }

    [Fact]
    public void FlashThenDim_ReturnsToOpen_AndReportsFlashDuration()
    {
        var g = OpenGate();
        var durations = new List<double>();
        g.FlashEnded += d => durations.Add(d);
        var transitions = new List<GateTransition>();
        g.Transitioned += t => transitions.Add(t);

        Assert.True(g.TryPassClick(20));
        Assert.Equal(GateState.Waiting, g.State);
        Assert.Equal(1, g.ClickSequence);
        F(g, 25, SlotClass.Dim);
        Assert.Equal(GateState.Waiting, g.State);
        F(g, 40, SlotClass.Lit);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 50, SlotClass.Lit);
        F(g, 60, SlotClass.Dim);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 65, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
        Assert.Single(durations);
        Assert.Equal(20, durations[0], 6);
        Assert.Contains(transitions, t => t.From == GateState.Open && t.To == GateState.Waiting && t.Reason == "click passed");
    }

    [Fact]
    public void FlashThenStayLit_LocksAfterHold()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Lit);
        F(g, 200, SlotClass.Lit);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 289, SlotClass.Lit);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 290, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
        Assert.False(g.TryPassClick(295));
    }

    [Fact]
    public void NothingChanges_FaultsWithTimeout_AndStillSwallows()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        for (double t = 25; t <= 1500; t += 25) F(g, t, SlotClass.Dim);
        Assert.Equal(GateState.Waiting, g.State);
        F(g, 1521, SlotClass.Dim);
        Assert.Equal(GateState.Fault, g.State);
        Assert.Equal(FaultReason.Timeout, g.Fault);
        F(g, 1530, SlotClass.Dim);
        F(g, 1540, SlotClass.Dim);
        F(g, 1550, SlotClass.Dim);
        Assert.Equal(GateState.Fault, g.State);
        Assert.False(g.TryPassClick(1555));
        Assert.Equal(1, g.PassedClicks);
        Assert.True(g.SwallowedClicks >= 1);
    }

    [Fact]
    public void VeryFastRepeatedClicks_OnlyFirstPasses()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        Assert.False(g.TryPassClick(21));
        Assert.False(g.TryPassClick(22));
        F(g, 30, SlotClass.Lit);
        Assert.False(g.TryPassClick(31));
        F(g, 40, SlotClass.Dim);
        Assert.False(g.TryPassClick(41));
        Assert.Equal(1, g.ClickSequence);
        Assert.Equal(1, g.PassedClicks);
        Assert.Equal(4, g.SwallowedClicks);
    }

    [Fact]
    public void StaleFrame_SwallowsClick()
    {
        var g = OpenGate();
        Assert.False(g.TryPassClick(10 + 251));
        Assert.Equal(1, g.StaleSwallows);
        Assert.Equal(GateState.Open, g.State);
        Assert.True(g.TryPassClick(10 + 250));
    }

    [Fact]
    public void UnknownWhileOpen_GoesIdleInArming_BlocksClicks_AndResumesOnDim()
    {
        var g = OpenGate();
        var transitions = new List<GateTransition>();
        g.Transitioned += t => transitions.Add(t);
        F(g, 15, SlotClass.Unknown);
        Assert.Equal(GateState.Arming, g.State);
        Assert.Equal(FaultReason.None, g.Fault);
        Assert.True(g.IsIdle);
        Assert.Equal("IDLE - hover the item", g.StatusText);
        Assert.Contains(transitions, t => t.From == GateState.Open && t.To == GateState.Arming);
        Assert.DoesNotContain(transitions, t => t.To == GateState.Fault);
        Assert.False(g.TryPassClick(16));
        F(g, 20, SlotClass.Dim);
        Assert.Equal(GateState.Arming, g.State);
        Assert.False(g.IsIdle);
        F(g, 25, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
        Assert.True(g.TryPassClick(26));
    }

    [Fact]
    public void Arming_StaysIdleOnUnknown_WithoutFaultingOnTimeout()
    {
        var g = new ClickGate();
        g.Arm(0);
        for (double t = 5; t <= 10000; t += 5) F(g, t, SlotClass.Unknown);
        Assert.Equal(GateState.Arming, g.State);
        Assert.True(g.IsIdle);
        Assert.False(g.TryPassClick(10001));
        F(g, 10005, SlotClass.Dim);
        F(g, 10010, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
        Assert.False(g.IsIdle);
    }

    [Fact]
    public void Arming_UnknownResetsTheLitRun_ThenLitLocks()
    {
        var g = new ClickGate();
        g.Arm(0);
        for (double t = 0; t < 200; t += 5) F(g, t, SlotClass.Lit);
        F(g, 200, SlotClass.Unknown);
        for (double t = 205; t < 450; t += 5) F(g, t, SlotClass.Lit);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 455, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void IsIdle_OnlyInArmingWithUnknownSlot()
    {
        var g = new ClickGate();
        Assert.False(g.IsIdle);
        g.Arm(0);
        F(g, 5, SlotClass.Unknown);
        Assert.True(g.IsIdle);
        F(g, 10, SlotClass.Lit);
        Assert.False(g.IsIdle);
        var o = OpenGate();
        F(o, 15, SlotClass.Unknown);
        Assert.True(o.IsIdle);
        o.Disarm(20);
        Assert.False(o.IsIdle);
    }

    [Fact]
    public void UnlockFromFault_ThenHeldLit_GoesToReleased_NotLocked()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 30, SlotClass.Unknown);
        Assert.Equal(GateState.Fault, g.State);
        g.Unlock(40);
        Assert.Equal(GateState.Arming, g.State);
        var transitions = new List<GateTransition>();
        g.Transitioned += t => transitions.Add(t);
        F(g, 45, SlotClass.Unknown);
        F(g, 1700, SlotClass.Unknown);                       // arming no longer times out
        Assert.Equal(GateState.Arming, g.State);
        F(g, 1705, SlotClass.Lit);
        F(g, 1954, SlotClass.Lit);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 1955, SlotClass.Lit);
        Assert.Equal(GateState.Released, g.State);
        Assert.DoesNotContain(transitions, t => t.To == GateState.Locked);
        Assert.True(g.TryPassClick(1956));
        // Released re-arms on DIM; a later lit slot locks again (the flag was cleared).
        F(g, 1960, SlotClass.Dim);
        F(g, 1965, SlotClass.Dim);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 1970, SlotClass.Lit);
        F(g, 2220, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void UnlockFromFault_ThenDim_Opens_AndALaterLitStillLocks()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 30, SlotClass.Unknown);
        g.Unlock(40);
        F(g, 45, SlotClass.Dim);
        F(g, 50, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
        F(g, 55, SlotClass.Lit);                              // unexpected lit while open
        F(g, 310, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void ArmAfterUnlockFromFault_ClearsTheOverride_LitLocks()
    {
        var f = OpenGate();
        Assert.True(f.TryPassClick(20));
        F(f, 30, SlotClass.Unknown);
        f.Unlock(40);
        f.Arm(41);                                            // explicit re-arm: not a user override any more
        F(f, 45, SlotClass.Lit);
        F(f, 300, SlotClass.Lit);
        Assert.Equal(GateState.Locked, f.State);
    }

    [Fact]
    public void Unlock_FromLocked_ThenReArmWhileLit_Locks()
    {
        var g = LockedGate();
        g.Unlock(301);
        Assert.Equal(GateState.Released, g.State);
        F(g, 310, SlotClass.Dim);
        F(g, 315, SlotClass.Dim);
        F(g, 320, SlotClass.Lit);
        F(g, 570, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void UnknownWhileWaiting_Faults_NotReopenedByDimAlone_OnlyUnlock()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 30, SlotClass.Unknown);
        Assert.Equal(GateState.Fault, g.State);
        for (double t = 35; t < 3000; t += 5) F(g, t, SlotClass.Dim);
        Assert.Equal(GateState.Fault, g.State);
        Assert.False(g.TryPassClick(3000));
        g.Unlock(3005);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 3010, SlotClass.Dim);
        F(g, 3015, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void FaultWithUnconfirmedClick_LateFlashIsAccepted()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 30, SlotClass.Unknown);
        F(g, 40, SlotClass.Lit);
        F(g, 60, SlotClass.Dim);
        F(g, 65, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void ArmWhileSteadilyLit_Locks()
    {
        var g = new ClickGate();
        g.Arm(0);
        for (double t = 0; t < 250; t += 5) F(g, t, SlotClass.Lit);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 250, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void ArmWhileDim_Opens()
    {
        var g = new ClickGate();
        g.Arm(0);
        F(g, 5, SlotClass.Dim);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 10, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
    }

    private static ClickGate LockedGate(GateOptions? o = null)
    {
        var g = new ClickGate();
        if (o != null) g.Options = o;
        g.Arm(0);
        F(g, 5, SlotClass.Lit);
        F(g, 300, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State); // locked at t=300
        return g;
    }

    [Fact]
    public void Locked_IgnoresDimDuringLock_UnlockReleases_AndStillLitRelocks()
    {
        var g = LockedGate();
        for (double t = 305; t < 600; t += 5) F(g, t, SlotClass.Dim);
        Assert.Equal(GateState.Locked, g.State);
        Assert.False(g.TryPassClick(600));
        g.Unlock(601);
        Assert.Equal(GateState.Released, g.State);
        Assert.Equal(FaultReason.None, g.Fault);
        g.Arm(602);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 605, SlotClass.Lit);
        F(g, 900, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void Unlock_FromLocked_GoesToReleased_WithReason()
    {
        var g = LockedGate();
        var transitions = new List<GateTransition>();
        g.Transitioned += t => transitions.Add(t);
        g.Unlock(301);
        Assert.Equal(GateState.Released, g.State);
        Assert.Contains(transitions, t => t.From == GateState.Locked && t.To == GateState.Released && t.Reason == "unlocked by user");
        Assert.True(g.TryPassClick(310));
    }

    [Fact]
    public void Locked_BecomesReleased_AfterMatchLockMs()
    {
        var g = LockedGate();
        var transitions = new List<GateTransition>();
        g.Transitioned += t => transitions.Add(t);
        F(g, 300 + 1199, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
        Assert.False(g.TryPassClick(1500));
        F(g, 300 + 1200, SlotClass.Lit);
        Assert.Equal(GateState.Released, g.State);
        Assert.Contains(transitions, t => t.From == GateState.Locked && t.To == GateState.Released && t.Reason == "match released");
    }

    [Fact]
    public void MatchLockMsZero_StaysLockedUntilUnlock()
    {
        var g = LockedGate(new GateOptions { MatchLockMs = 0 });
        for (double t = 305; t < 60000; t += 100) F(g, t, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
        Assert.False(g.TryPassClick(60001));
        g.Unlock(60002);
        Assert.Equal(GateState.Released, g.State);
    }

    [Fact]
    public void Released_PassesClicks_EvenWithStaleFrames_WithoutStateChange()
    {
        var g = LockedGate();
        g.Unlock(301);
        Assert.Equal(GateState.Released, g.State);
        Assert.True(g.TryPassClick(302));
        Assert.True(g.TryPassClick(302 + 10000)); // last frame is far older than StaleFrameMs
        Assert.Equal(GateState.Released, g.State);
        Assert.Equal(0, g.StaleSwallows);
        Assert.Equal(0, g.ClickSequence);
    }

    [Fact]
    public void Released_ToArming_OnlyAfterConfirmFramesDim()
    {
        var g = LockedGate();
        g.Unlock(301);
        var transitions = new List<GateTransition>();
        g.Transitioned += t => transitions.Add(t);
        F(g, 310, SlotClass.Dim);
        Assert.Equal(GateState.Released, g.State);
        F(g, 315, SlotClass.Unknown);   // resets the count
        F(g, 320, SlotClass.Dim);
        Assert.Equal(GateState.Released, g.State);
        F(g, 325, SlotClass.Dim);
        Assert.Equal(GateState.Arming, g.State);
        Assert.Contains(transitions, t => t.From == GateState.Released && t.To == GateState.Arming && t.Reason == "re-armed: slot dim");
        F(g, 330, SlotClass.Dim);
        F(g, 335, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void Released_LitFramesKeepReleased_AndResetDimCount()
    {
        var g = LockedGate();
        g.Unlock(301);
        F(g, 310, SlotClass.Dim);
        F(g, 315, SlotClass.Lit);
        F(g, 320, SlotClass.Dim);
        Assert.Equal(GateState.Released, g.State);
        for (double t = 325; t < 5000; t += 5) F(g, t, SlotClass.Lit);
        Assert.Equal(GateState.Released, g.State);
        Assert.True(g.TryPassClick(5001));
    }

    [Fact]
    public void ArmingFromReleased_RelocksOnHeldLit()
    {
        var g = LockedGate();
        g.Unlock(301);
        F(g, 310, SlotClass.Dim);
        F(g, 315, SlotClass.Dim);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 320, SlotClass.Lit);
        F(g, 569, SlotClass.Lit);
        Assert.Equal(GateState.Arming, g.State);
        F(g, 570, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
        Assert.False(g.TryPassClick(571));
    }

    [Fact]
    public void Released_DisarmToggleWorks()
    {
        var g = LockedGate();
        F(g, 1500, SlotClass.Dim);
        Assert.Equal(GateState.Released, g.State);
        g.Disarm(1501);
        Assert.Equal(GateState.Disarmed, g.State);
    }

    [Fact]
    public void Unlock_FromFault_GoesToArming()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(12));
        F(g, 15, SlotClass.Unknown);
        Assert.Equal(GateState.Fault, g.State);
        g.Unlock(20);
        Assert.Equal(GateState.Arming, g.State);
    }

    [Fact]
    public void TooltipChangedThenLitHeld_LocksAfterMatchHold()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 50, SlotClass.Lit, tip: true);
        F(g, 200, SlotClass.Lit, tip: true);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 299, SlotClass.Lit, tip: true);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 300, SlotClass.Lit, tip: true);
        Assert.Equal(GateState.Locked, g.State);
        Assert.False(g.TryPassClick(310));
    }

    [Fact]
    public void TooltipPath_ReopensOnlyAfterSettleFloorStableFramesAndDim()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 50, SlotClass.Dim, tip: true);
        F(g, 60, SlotClass.Dim, tip: true);   // stable 3, dim 3, but only 20 ms since the first change
        Assert.Equal(GateState.Settling, g.State);
        F(g, 119, SlotClass.Dim, tip: true);  // 79 ms < TooltipSettleMs 80
        Assert.Equal(GateState.Settling, g.State);
        F(g, 120, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void TooltipPath_NeedsTooltipStableFrames()
    {
        var g = OpenGate(new GateOptions { TooltipSettleMs = 0, TooltipStableFrames = 3 });
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);                 // stable 1, dim 1
        F(g, 45, SlotClass.Dim, tip: true, stable: false);  // tooltip moved: stable 0, dim 0
        F(g, 50, SlotClass.Dim, tip: true);                 // stable 1, dim 1
        F(g, 55, SlotClass.Dim, tip: true);                 // stable 2, dim 2
        Assert.Equal(GateState.Settling, g.State);          // needs 3 stable frames
        F(g, 60, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void TooltipChangeDuringDimRun_ResetsTheDimCount()
    {
        var g = OpenGate(new GateOptions { TooltipSettleMs = 0, TooltipStableFrames = 1 });
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);                  // dim 1
        F(g, 45, SlotClass.Dim, tip: true, stable: false);   // reset, this frame is not counted
        F(g, 50, SlotClass.Dim, tip: true);                  // dim 1 only
        Assert.Equal(GateState.Settling, g.State);
        F(g, 55, SlotClass.Dim, tip: true);                  // dim 2
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void LitThenDim_ViaTooltipPath_StillWaitsForStableDimAndFloor()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);
        F(g, 50, SlotClass.Lit, tip: true);       // flash
        F(g, 60, SlotClass.Dim, tip: true);       // dim 1
        F(g, 65, SlotClass.Dim, tip: true);       // dim 2: the old flash shortcut would open here
        Assert.Equal(GateState.Settling, g.State);
        F(g, 119, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Settling, g.State);
        F(g, 120, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void LitThenDim_DimRunRestartsAfterTheFlash()
    {
        var g = OpenGate(new GateOptions { TooltipSettleMs = 0, TooltipStableFrames = 1 });
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);
        F(g, 50, SlotClass.Lit, tip: true);
        F(g, 55, SlotClass.Dim, tip: true);       // dim 1 after the flash
        Assert.Equal(GateState.Settling, g.State);
        F(g, 60, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void FlashOnlyWithTooltipRegion_UsesFirstLitAsReference()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Lit, hasTip: true);
        F(g, 50, SlotClass.Dim, hasTip: true);
        F(g, 55, SlotClass.Dim, hasTip: true);
        Assert.Equal(GateState.Settling, g.State);   // 15 ms since the flash start < 80
        F(g, 120, SlotClass.Dim, hasTip: true);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void TooltipChangeStartTime_IsUsedAsFirstChange()
    {
        var g = OpenGate(new GateOptions { TooltipSettleMs = 80, TooltipStableFrames = 1 });
        Assert.True(g.TryPassClick(20));
        F(g, 60, SlotClass.Dim, tip: true, start: 40);  // confirmed late; change really began at 40
        F(g, 100, SlotClass.Dim, tip: true, start: 40);
        Assert.Equal(GateState.Settling, g.State);       // 60 ms since 40
        F(g, 120, SlotClass.Dim, tip: true, start: 40);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void MatchViaTooltipPath_LearnsLag_RaisesFloor_AndNeverLowersIt()
    {
        var g = OpenGate();
        var learned = new List<(double lag, double floor)>();
        g.HighlightLagObserved += (l, f) => learned.Add((l, f));

        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);
        F(g, 160, SlotClass.Lit, tip: true);      // highlight 120 ms after the first tooltip change
        F(g, 410, SlotClass.Lit, tip: true);
        Assert.Equal(GateState.Locked, g.State);
        Assert.Equal(new[] { (120.0, 180.0) }, learned.ToArray());
        Assert.Equal(120, g.Options.ObservedHighlightLagMs);
        Assert.Equal(180, g.Options.EffectiveSettleMs);

        // A later match with a smaller lag does not lower it.
        g.Unlock(500);
        g.Arm(501);
        F(g, 505, SlotClass.Dim);
        F(g, 510, SlotClass.Dim);
        Assert.Equal(GateState.Open, g.State);
        Assert.True(g.TryPassClick(520));
        F(g, 540, SlotClass.Dim, tip: true);
        F(g, 600, SlotClass.Lit, tip: true);      // lag 60
        F(g, 860, SlotClass.Lit, tip: true);
        Assert.Equal(GateState.Locked, g.State);
        Assert.Single(learned);
        Assert.Equal(120, g.Options.ObservedHighlightLagMs);
    }

    [Fact]
    public void LearnedLag_RaisesTheOpenFloor()
    {
        var g = OpenGate(new GateOptions { ObservedHighlightLagMs = 120 });   // floor 180
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);
        F(g, 50, SlotClass.Dim, tip: true);
        F(g, 60, SlotClass.Dim, tip: true);
        F(g, 219, SlotClass.Dim, tip: true);      // 179 ms since 40
        Assert.Equal(GateState.Settling, g.State);
        F(g, 220, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void FlashFirstMatch_DoesNotLearnLag()
    {
        var g = OpenGate();
        int raised = 0;
        g.HighlightLagObserved += (_, _) => raised++;
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Lit, hasTip: true);
        F(g, 100, SlotClass.Lit, tip: true, start: 100);   // tooltip change only after the highlight
        F(g, 400, SlotClass.Lit, tip: true, start: 100);
        Assert.Equal(GateState.Locked, g.State);
        Assert.Equal(0, raised);
    }

    [Fact]
    public void ClickResolved_ReportsTimingRelativeToClick()
    {
        var g = OpenGate();
        var timings = new List<ClickTiming>();
        g.ClickResolved += t => timings.Add(t);
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Dim, tip: true);
        F(g, 50, SlotClass.Dim, tip: true);
        F(g, 60, SlotClass.Dim, tip: true);
        F(g, 120, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Open, g.State);
        var t = Assert.Single(timings);
        Assert.Equal(20, t.TipMs);
        Assert.Equal(40, t.StableMs);
        Assert.True(double.IsNaN(t.LitMs));
        Assert.Equal(100, t.OpenMs);
        Assert.Equal("timing: tip+20ms stable+40ms lit- open+100ms", t.Format());
    }

    [Fact]
    public void ClickResolved_ReportedOnceForMatchAndTimeout()
    {
        var g = OpenGate();
        var timings = new List<ClickTiming>();
        g.ClickResolved += t => timings.Add(t);
        Assert.True(g.TryPassClick(20));
        F(g, 40, SlotClass.Lit, hasTip: true);
        F(g, 300, SlotClass.Lit, hasTip: true);
        Assert.Equal(GateState.Locked, g.State);
        Assert.Equal("match", Assert.Single(timings).Outcome);
        Assert.Equal(20, timings[0].LitMs);

        g = OpenGate();
        timings.Clear();
        g.ClickResolved += t => timings.Add(t);
        Assert.True(g.TryPassClick(20));
        for (double t = 25; t <= 1530; t += 25) F(g, t, SlotClass.Dim, hasTip: true);
        Assert.Equal(GateState.Fault, g.State);
        Assert.Equal("timeout", Assert.Single(timings).Outcome);
        Assert.Contains("[timeout]", timings[0].Format());
    }

    [Fact]
    public void OptionDefaults_AreTheNewSettleRule()
    {
        var o = new GateOptions();
        Assert.Equal(40, o.TooltipSettleMs);
        Assert.Equal(2, o.TooltipStableFrames);
        Assert.Equal(40, o.EffectiveSettleMs);
        o.ObservedHighlightLagMs = 100;
        Assert.Equal(160, o.EffectiveSettleMs);
        o.TooltipStableFrames = 0;
        o.Validate();
        Assert.Equal(1, o.TooltipStableFrames);
    }

    [Fact]
    public void FaultMessages_NameTheReasonAndKey()
    {
        Assert.Equal("No change seen after click – press F7 to continue", ClickGate.FaultMessage(FaultReason.Timeout, "F7"));
        Assert.Contains("keep hovering the item (press F7)", ClickGate.FaultMessage(FaultReason.Unreadable, "F7"));
        Assert.Equal("Screen capture stalled – press F7 / Right-click to continue", ClickGate.FaultMessage(FaultReason.StaleCapture, "F7 / Right-click"));
    }

    [Fact]
    public void Disarmed_PassesClicks_WithoutTransition()
    {
        var g = new ClickGate();
        Assert.True(g.TryPassClick(1));
        Assert.Equal(GateState.Disarmed, g.State);
        Assert.Equal(0, g.ClickSequence);
        var o = OpenGate();
        o.Disarm(50);
        Assert.True(o.TryPassClick(60));
        Assert.Equal(GateState.Disarmed, o.State);
    }

    [Fact]
    public void FramesBeforeClick_AreIgnoredInWaiting()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(100));
        F(g, 95, SlotClass.Lit);
        F(g, 99, SlotClass.Unknown);
        Assert.Equal(GateState.Waiting, g.State);
        F(g, 105, SlotClass.Lit);
        Assert.Equal(GateState.Settling, g.State);
    }

    [Fact]
    public void UnexpectedLitWhileOpen_Blocks()
    {
        var g = OpenGate();
        F(g, 15, SlotClass.Lit);
        Assert.Equal(GateState.Settling, g.State);
        Assert.False(g.TryPassClick(16));
        F(g, 300, SlotClass.Lit);
        Assert.Equal(GateState.Locked, g.State);
    }

    [Fact]
    public void SettlingTimeout_Faults_KeepingUpdateSeen_ThenRecoversOnDim()
    {
        var g = OpenGate();
        Assert.True(g.TryPassClick(20));
        F(g, 30, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Settling, g.State);
        // Tooltip stays "changed" but slot flaps unknown: fault, then dim confirms and settle passes.
        F(g, 40, SlotClass.Unknown, tip: true);
        Assert.Equal(GateState.Fault, g.State);
        F(g, 400, SlotClass.Dim, tip: true);
        F(g, 405, SlotClass.Dim, tip: true);
        Assert.Equal(GateState.Open, g.State);
    }

    [Fact]
    public void Options_Validate_ClampsHoldBelowTimeout()
    {
        var o = new GateOptions { MatchHoldMs = 5000, TimeoutMs = 1000, ConfirmFrames = 0 };
        o.Validate();
        Assert.True(o.MatchHoldMs < o.TimeoutMs);
        Assert.Equal(1, o.ConfirmFrames);
    }
}

