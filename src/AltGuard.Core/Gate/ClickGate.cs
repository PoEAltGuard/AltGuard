using AltGuard.Core.Imaging;

namespace AltGuard.Core.Gate;

/// <summary>
/// Decides whether a physical left click may pass. Fail closed: anything ambiguous blocks.
/// Paused (window closed, set by the anchor logic) is entered and left on the engine thread; the hook decides its own clicks with PausedClickPolicy.
/// Threading contract: <see cref="TryPassClick"/> and the read-only properties may be called from the
/// hook thread. Everything else (OnFrame, Arm, Disarm, Unlock, ForceFault, Options setter) must be
/// called from the single engine thread. State lives in a volatile int. The only hook-side transition is
/// Open to ClickPending (Interlocked.CompareExchange) followed by ClickPending to Waiting; every
/// engine-side transition out of Open also uses CAS, and if the CAS fails a click won the race and the
/// frame is processed under the new state on the next frame.
/// </summary>
public sealed class ClickGate
{
    private int _state = (int)GateState.Disarmed;
    private volatile int _fault = (int)FaultReason.None;
    private long _clickSequence;
    private double _clickTimeMs;
    private double _lastFrameMs = double.NegativeInfinity;
    private long _passed, _swallowed, _staleSwallows;
    private volatile GateOptions _options = new();

    // Engine-thread-only data.
    private long _seenSeq;
    private double _enteredMs;
    private double _lockedAtMs;
    private double _litRunStart = double.NaN;
    private double _clickT = double.NaN;
    private double _firstTipMs = double.NaN;
    private double _firstLitMs = double.NaN;
    private double _stableAtMs = double.NaN;
    private int _stableCount;
    private int _dimCount;
    private bool _updateSeen;
    private bool _pendingClick;
    private bool _timingPending;
    private bool _unlockedFromFault;
    private volatile int _lastSlot = (int)SlotClass.Dim;
    private double _pauseRunStartMs = double.NaN;
    private int _anchorSeenCount;
    private double _pausedConfirmMs = double.NegativeInfinity;
    private long _pausedPassed;

    public event Action<GateTransition>? Transitioned;
    public event Action<double>? FlashEnded;
    /// <summary>Raised (engine thread) once per resolved click: gate reopened, matched, or timed out.</summary>
    public event Action<ClickTiming>? ClickResolved;
    /// <summary>Raised (engine thread) when a match shows a larger tooltip-to-highlight lag than learned so far: (lagMs, new floor ms).</summary>
    public event Action<double, double>? HighlightLagObserved;

    public GateState State => (GateState)Volatile.Read(ref _state);
    public FaultReason Fault => (FaultReason)_fault;
    /// <summary>Time (frame clock, ms) the gate last entered Locked.</summary>
    public double LockedAtMs => Volatile.Read(ref _lockedAtMs);
    public long ClickSequence => Interlocked.Read(ref _clickSequence);
    public double ClickTimeMs => Volatile.Read(ref _clickTimeMs);
    public double LastFrameTimeMs => Volatile.Read(ref _lastFrameMs);
    public long PassedClicks => Interlocked.Read(ref _passed);
    public long SwallowedClicks => Interlocked.Read(ref _swallowed);
    public long StaleSwallows => Interlocked.Read(ref _staleSwallows);
    /// <summary>Left clicks the hook let through while Paused.</summary>
    public long PausedPassedClicks => Interlocked.Read(ref _pausedPassed);
    /// <summary>While Paused: slot capture START time (frame clock, ms) of the latest frame that read the slot Unknown with the anchor absent. Negative infinity until such a frame was seen.</summary>
    public double PausedConfirmSlotCaptureMs => Volatile.Read(ref _pausedConfirmMs);

    /// <summary>True while the gate sits in Arming and the last frame read the slot as Unknown (nothing hovered / unreadable): an idle state, clicks stay blocked.</summary>
    public bool IsIdle => State == GateState.Arming && _lastSlot == (int)SlotClass.Unknown;

    public GateOptions Options
    {
        get => _options;
        set { var o = value.Clone(); o.Validate(); _options = o; }
    }

    public string StatusText
    {
        get
        {
            switch (State)
            {
                case GateState.Disarmed: return "DISARMED";
                case GateState.Arming: return IsIdle ? "IDLE - hover the item" : "SETTLING (arming)";
                case GateState.Open: return "ARMED - OPEN";
                case GateState.ClickPending:
                case GateState.Waiting: return "WAITING";
                case GateState.Settling: return "SETTLING";
                case GateState.Locked: return "LOCKED - match";
                case GateState.Paused: return "PAUSED - window closed";
                case GateState.Released: return "MATCH RELEASED";
                default:
                    switch (Fault)
                    {
                        case FaultReason.Timeout: return "UNKNOWN - timeout";
                        case FaultReason.StaleCapture: return "UNKNOWN - stale capture";
                        default: return "UNKNOWN - unreadable";
                    }
            }
        }
    }

    /// <summary>Hook thread. No allocation, events or locks.</summary>
    public bool TryPassClick(double nowMs)
    {
        int s = Volatile.Read(ref _state);
        if (s == (int)GateState.Disarmed || s == (int)GateState.Released) return true;
        if (s != (int)GateState.Open)
        {
            Interlocked.Increment(ref _swallowed);
            return false;
        }
        if (nowMs - Volatile.Read(ref _lastFrameMs) > _options.StaleFrameMs)
        {
            Interlocked.Increment(ref _staleSwallows);
            Interlocked.Increment(ref _swallowed);
            return false;
        }
        if (Interlocked.CompareExchange(ref _state, (int)GateState.ClickPending, (int)GateState.Open) != (int)GateState.Open)
        {
            Interlocked.Increment(ref _swallowed);
            return false;
        }
        Volatile.Write(ref _clickTimeMs, nowMs);
        Interlocked.Increment(ref _clickSequence);
        Interlocked.Increment(ref _passed);
        Interlocked.CompareExchange(ref _state, (int)GateState.Waiting, (int)GateState.ClickPending);
        return true;
    }

    /// <summary>Hook thread: counts a left click swallowed by the paused-window rules (no allocation).</summary>
    public void CountSwallowed() => Interlocked.Increment(ref _swallowed);

    /// <summary>Hook thread: counts a left click let through while Paused.</summary>
    public void CountPausedPass() => Interlocked.Increment(ref _pausedPassed);

    // ---------------------------------------------------------------- engine thread

    public void Arm(double nowMs)
    {
        ResetPauseRun();
        ResetRun();
        _pendingClick = false;
        _seenSeq = ClickSequence;
        _enteredMs = nowMs;
        _fault = (int)FaultReason.None;
        _unlockedFromFault = false;
        Move(GateState.Arming, nowMs, "armed", force: true);
    }

    public void Disarm(double nowMs)
    {
        ResetPauseRun();
        ResetRun();
        _pendingClick = false;
        _unlockedFromFault = false;
        _fault = (int)FaultReason.None;
        if (State != GateState.Disarmed) Move(GateState.Disarmed, nowMs, "disarmed", force: true);
    }

    public void Unlock(double nowMs)
    {
        var s = State;
        if (s != GateState.Locked && s != GateState.Fault) return;
        ResetPauseRun();
        ResetRun();
        _pendingClick = false;
        _seenSeq = ClickSequence;
        _enteredMs = nowMs;
        _fault = (int)FaultReason.None;
        if (s == GateState.Locked)
        {
            // After a match the lock ends at once; the gate re-arms by itself when the slot reads DIM.
            _unlockedFromFault = false;
            Move(GateState.Released, nowMs, "unlocked by user", force: true);
            return;
        }
        // User override of a fault: the user has acknowledged the item, so a lit slot while re-arming goes to Released, not Locked.
        _unlockedFromFault = true;
        Move(GateState.Arming, nowMs, "unlock", force: true);
    }

    /// <summary>Plain-language text for a fault, with the unlock key name.</summary>
    public static string FaultMessage(FaultReason reason, string unlockKey) => reason switch
    {
        FaultReason.Timeout => "No change seen after click – press " + unlockKey + " to continue",
        FaultReason.StaleCapture => "Screen capture stalled – press " + unlockKey + " to continue",
        _ => "Can't read the slot – keep hovering the item (press " + unlockKey + ")",
    };

    /// <summary>Engine thread: put the gate into an unconfirmed Fault (used after engine errors). Does nothing when disarmed.</summary>
    public void ForceFault(double nowMs, FaultReason reason, string why)
    {
        var s = State;
        if (s == GateState.Disarmed || s == GateState.Locked) return;
        ResetPauseRun();
        ResetRun();
        _pendingClick = true;
        _updateSeen = false;
        _unlockedFromFault = false;
        EnterFault(s, nowMs, reason, why);
    }

    public void OnFrame(in FrameObservation f)
    {
        Volatile.Write(ref _lastFrameMs, f.TimeMs);
        _lastSlot = (int)f.Slot;
        var s = State;
        if (s == GateState.Paused)
        {
            FramePaused(f);
            return;
        }
        if (s != GateState.Disarmed && TrackPause(f, s)) return;
        switch (s)
        {
            case GateState.Disarmed:
            case GateState.ClickPending:
                return;
            case GateState.Locked: FrameLocked(f); return;
            case GateState.Released: FrameReleased(f); return;
            case GateState.Arming: FrameArming(f); return;
            case GateState.Open: FrameOpen(f); return;
            case GateState.Waiting: FrameWaiting(f); return;
            case GateState.Settling: FrameSettle(f, false); return;
            case GateState.Fault: FrameSettle(f, true); return;
        }
    }

    private void ResetRun()
    {
        _litRunStart = double.NaN;
        _firstTipMs = double.NaN;
        _firstLitMs = double.NaN;
        _stableAtMs = double.NaN;
        _stableCount = 0;
        _dimCount = 0;
        _updateSeen = false;
        _timingPending = false;
    }

    private double Rel(double t) => double.IsNaN(t) ? double.NaN : Math.Max(0, t - _clickT);

    private void EmitTiming(double nowMs, string outcome)
    {
        if (!_timingPending) return;
        _timingPending = false;
        var h = ClickResolved;
        if (h == null) return;
        h(new ClickTiming(Rel(_firstTipMs), Rel(_stableAtMs), Rel(_firstLitMs), outcome == "open" ? Rel(nowMs) : double.NaN, outcome));
    }

    /// <summary>Tooltip frame-to-frame bookkeeping for a click that is being resolved.</summary>
    private void TrackTooltip(in FrameObservation f)
    {
        var o = _options;
        if (f.TooltipChanged && double.IsNaN(_firstTipMs))
        {
            double start = double.IsNaN(f.TooltipChangeStartMs) ? f.TimeMs : Math.Min(f.TooltipChangeStartMs, f.TimeMs);
            _firstTipMs = double.IsNaN(_clickT) ? start : Math.Max(start, _clickT);
        }
        if (f.TooltipStable)
        {
            _stableCount++;
            if (_stableCount >= o.TooltipStableFrames && double.IsNaN(_stableAtMs)) _stableAtMs = f.TimeMs;
        }
        else
        {
            _stableCount = 0;
            _dimCount = 0;
            _stableAtMs = double.NaN;
        }
    }

    /// <summary>Learns the tooltip-to-highlight lag when a match came through the tooltip path.</summary>
    private void LearnLag()
    {
        if (double.IsNaN(_firstTipMs) || double.IsNaN(_firstLitMs) || _firstTipMs > _firstLitMs) return;
        double lag = _firstLitMs - _firstTipMs;
        var o = _options;
        if (lag <= o.ObservedHighlightLagMs) return;
        var n = o.Clone();
        n.ObservedHighlightLagMs = lag;
        n.Validate();
        _options = n;
        HighlightLagObserved?.Invoke(lag, n.EffectiveSettleMs);
    }

    /// <summary>Engine-side state change. From Open (non-forced) this uses CAS and may fail (a click won).</summary>
    private bool Move(GateState to, double t, string reason, bool force = false)
    {
        var from = State;
        if (to == GateState.Locked) _lockedAtMs = t;
        if (from == GateState.Open && !force)
        {
            if (Interlocked.CompareExchange(ref _state, (int)to, (int)GateState.Open) != (int)GateState.Open) return false;
        }
        else
        {
            Volatile.Write(ref _state, (int)to);
        }
        Transitioned?.Invoke(new GateTransition(t, from, to, reason));
        return true;
    }

    private void EnterFault(GateState from, double t, FaultReason reason, string why)
    {
        _fault = (int)reason;
        if (from == GateState.Open)
        {
            if (Interlocked.CompareExchange(ref _state, (int)GateState.Fault, (int)GateState.Open) != (int)GateState.Open)
                return;
        }
        else
        {
            Volatile.Write(ref _state, (int)GateState.Fault);
        }
        _enteredMs = t;
        Transitioned?.Invoke(new GateTransition(t, from, GateState.Fault, why));
    }

    private void ResetPauseRun()
    {
        _pauseRunStartMs = double.NaN;
        _anchorSeenCount = 0;
    }

    /// <summary>
    /// Pause detection for the states that may pause (Arming, Open, Fault, Locked, Released; never ClickPending, Waiting or
    /// Settling). The run counts frames with the slot Unknown AND the anchor clearly Absent; any other frame (slot readable,
    /// anchor Present, Ambiguous or not captured) restarts it. Returns true when the gate moved to Paused on this frame.
    /// </summary>
    private bool TrackPause(in FrameObservation f, GateState s)
    {
        if (s != GateState.Arming && s != GateState.Open && s != GateState.Fault && s != GateState.Locked && s != GateState.Released)
        {
            ResetPauseRun();
            return false;
        }
        var o = _options;
        if (!o.PauseEnabled || f.Slot != SlotClass.Unknown || f.Anchor != AnchorState.Absent)
        {
            ResetPauseRun();
            return false;
        }
        if (double.IsNaN(_pauseRunStartMs)) _pauseRunStartMs = f.TimeMs;
        if (f.TimeMs - _pauseRunStartMs < o.PauseDelayMs) return false;
        // Fresh state for the Paused episode. The confirm time is reset before the state changes so the hook never sees a stale one.
        Volatile.Write(ref _pausedConfirmMs, double.NegativeInfinity);
        if (!Move(GateState.Paused, f.TimeMs, "window closed", force: false)) return false; // a click won the race from Open
        ResetRun();
        _pendingClick = false;
        _unlockedFromFault = false;
        _fault = (int)FaultReason.None;
        ResetPauseRun();
        return true;
    }

    /// <summary>
    /// Paused: the window is closed. Any readable slot, or the anchor back for ConfirmFrames consecutive frames, re-arms
    /// (Arming, never Open) so the normal rules read the slot again. A frame with the slot Unknown and the anchor Absent
    /// publishes its slot capture start time for the hook.
    /// </summary>
    private void FramePaused(in FrameObservation f)
    {
        if (f.Slot != SlotClass.Unknown)
        {
            ResumeFromPause(f.TimeMs, "window reopened: slot readable");
            return;
        }
        if (f.Anchor == AnchorState.Present || f.Anchor == AnchorState.Ambiguous)
        {
            // The window may be coming back: clicks near the item are held until it is confirmed closed again.
            Volatile.Write(ref _pausedConfirmMs, double.NegativeInfinity);
            _anchorSeenCount++;
            if (_anchorSeenCount >= _options.ConfirmFrames)
            {
                ResumeFromPause(f.TimeMs, "window reopened: anchor back");
                return;
            }
            return;
        }
        _anchorSeenCount = 0;
        if (f.Anchor == AnchorState.Absent && !double.IsNaN(f.SlotCaptureStartMs))
            Volatile.Write(ref _pausedConfirmMs, f.SlotCaptureStartMs);
    }

    private void ResumeFromPause(double t, string why)
    {
        ResetRun();
        ResetPauseRun();
        _pendingClick = false;
        _seenSeq = ClickSequence;
        _enteredMs = t;
        _fault = (int)FaultReason.None;
        _unlockedFromFault = false;
        Volatile.Write(ref _pausedConfirmMs, double.NegativeInfinity);
        Move(GateState.Arming, t, why, force: true);
    }

    private void FrameArming(in FrameObservation f)
    {
        var o = _options;
        switch (f.Slot)
        {
            case SlotClass.Lit:
                if (double.IsNaN(_litRunStart)) _litRunStart = f.TimeMs;
                _dimCount = 0;
                if (f.TimeMs - _litRunStart >= o.MatchHoldMs)
                {
                    if (_unlockedFromFault)
                    {
                        // The user already acknowledged this item by unlocking the fault: pass instead of locking.
                        _unlockedFromFault = false;
                        ResetRun();
                        _pendingClick = false;
                        _dimCount = 0;
                        _enteredMs = f.TimeMs;
                        Move(GateState.Released, f.TimeMs, "lit after unlock: released", force: true);
                        return;
                    }
                    Move(GateState.Locked, f.TimeMs, "lit on arm");
                    return;
                }
                break;
            case SlotClass.Dim:
                _litRunStart = double.NaN;
                _dimCount++;
                if (_dimCount >= o.ConfirmFrames)
                {
                    _pendingClick = false;
                    _unlockedFromFault = false;
                    ResetRun();
                    Move(GateState.Open, f.TimeMs, "dim confirmed");
                    return;
                }
                break;
            default:
                // Unknown: stay in Arming (idle, clicks blocked). There is no timeout; hovering the item resumes the guard.
                _litRunStart = double.NaN;
                _dimCount = 0;
                break;
        }
    }

    private void FrameLocked(in FrameObservation f)
    {
        double lockMs = _options.MatchLockMs;
        if (lockMs <= 0 || f.TimeMs - _lockedAtMs < lockMs) return;
        ResetRun();
        _pendingClick = false;
        Move(GateState.Released, f.TimeMs, "match released", force: true);
    }

    /// <summary>Clicks pass in Released. Once the slot reads DIM for ConfirmFrames frames the gate re-arms (Arming, then Open).</summary>
    private void FrameReleased(in FrameObservation f)
    {
        if (f.Slot != SlotClass.Dim)
        {
            _dimCount = 0;
            return;
        }
        _dimCount++;
        if (_dimCount < _options.ConfirmFrames) return;
        ResetRun();
        _pendingClick = false;
        _seenSeq = ClickSequence;
        _enteredMs = f.TimeMs;
        _fault = (int)FaultReason.None;
        _unlockedFromFault = false;
        Move(GateState.Arming, f.TimeMs, "re-armed: slot dim", force: true);
    }

    private void FrameOpen(in FrameObservation f)
    {
        if (f.Slot == SlotClass.Lit)
        {
            ResetRun();
            _updateSeen = true;
            _litRunStart = f.TimeMs;
            _firstLitMs = f.TimeMs;
            _enteredMs = f.TimeMs;
            _pendingClick = false;
            Move(GateState.Settling, f.TimeMs, "unexpected lit");
        }
        else if (f.Slot == SlotClass.Unknown)
        {
            // Nothing readable while idle (item not hovered, capture glitch): block and wait in Arming, not an error.
            ResetRun();
            if (Move(GateState.Arming, f.TimeMs, "idle: slot unreadable while open"))
            {
                _pendingClick = false;
                _unlockedFromFault = false;
                _seenSeq = ClickSequence;
                _enteredMs = f.TimeMs;
                _fault = (int)FaultReason.None;
            }
        }
    }

    private void BeginWaiting()
    {
        _seenSeq = ClickSequence;
        ResetRun();
        _pendingClick = true;
        _timingPending = true;
        _clickT = ClickTimeMs;
        _enteredMs = ClickTimeMs;
        Transitioned?.Invoke(new GateTransition(ClickTimeMs, GateState.Open, GateState.Waiting, "click passed"));
    }

    private void FrameWaiting(in FrameObservation f)
    {
        if (ClickSequence != _seenSeq) BeginWaiting();
        double clickT = ClickTimeMs;
        var o = _options;
        if (f.TimeMs - _enteredMs > o.TimeoutMs)
        {
            EmitTiming(f.TimeMs, "timeout");
            EnterFault(GateState.Waiting, f.TimeMs, FaultReason.Timeout, "no update seen");
            return;
        }
        if (f.TimeMs < clickT) return;
        bool tip = f.HasTooltip || f.TooltipChanged;
        if (tip) TrackTooltip(f);
        if (f.Slot == SlotClass.Unknown)
        {
            EnterFault(GateState.Waiting, f.TimeMs, FaultReason.Unreadable, "unknown while waiting");
            return;
        }
        if (f.Slot == SlotClass.Lit)
        {
            _updateSeen = true;
            _litRunStart = f.TimeMs;
            _firstLitMs = f.TimeMs;
            _dimCount = 0;
            _enteredMs = f.TimeMs;
            Move(GateState.Settling, f.TimeMs, "flash seen");
            return;
        }
        if (f.TooltipChanged)
        {
            _updateSeen = true;
            _dimCount = 0;
            _enteredMs = f.TimeMs;
            if (Move(GateState.Settling, f.TimeMs, "tooltip changed"))
                SettleCore(f, false);
        }
    }

    private void FrameSettle(in FrameObservation f, bool inFault)
    {
        var o = _options;
        if (!inFault && f.TimeMs - _enteredMs > o.TimeoutMs)
        {
            EmitTiming(f.TimeMs, "timeout");
            EnterFault(GateState.Settling, f.TimeMs, FaultReason.Timeout, "settle timeout");
            return;
        }
        if ((f.HasTooltip || f.TooltipChanged) && _pendingClick) TrackTooltip(f);
        SettleCore(f, inFault);
    }

    /// <summary>
    /// Settling / fault-recovery frame logic. With a tooltip region and a click being resolved the gate reopens only when
    /// an update was seen, the tooltip was stable for TooltipStableFrames frames, the slot read DIM for ConfirmFrames
    /// frames after the latest tooltip change, and the effective settle floor has passed since the first tooltip change.
    /// </summary>
    private void SettleCore(in FrameObservation f, bool inFault)
    {
        var o = _options;
        bool tipRules = (f.HasTooltip || f.TooltipChanged) && _pendingClick;

        switch (f.Slot)
        {
            case SlotClass.Lit:
                if (double.IsNaN(_litRunStart)) _litRunStart = f.TimeMs;
                if (double.IsNaN(_firstLitMs)) _firstLitMs = f.TimeMs;
                _dimCount = 0;
                _updateSeen = true;
                if (f.TimeMs - _litRunStart >= o.MatchHoldMs)
                {
                    double held = f.TimeMs - _litRunStart;
                    if (_pendingClick)
                    {
                        LearnLag();
                        EmitTiming(f.TimeMs, "match");
                    }
                    _pendingClick = false;
                    Move(GateState.Locked, f.TimeMs, "match: lit " + ((long)held).ToString() + "ms");
                }
                return;

            case SlotClass.Unknown:
                _litRunStart = double.NaN;
                _dimCount = 0;
                if (!inFault) EnterFault(GateState.Settling, f.TimeMs, FaultReason.Unreadable, "unknown while settling");
                return;
        }

        // DIM
        if (!double.IsNaN(_litRunStart))
        {
            double dur = f.TimeMs - _litRunStart;
            _litRunStart = double.NaN;
            FlashEnded?.Invoke(dur);
        }
        if (inFault && _pendingClick && !_updateSeen && f.TooltipChanged)
        {
            _updateSeen = true;
            _dimCount = 0;
            return;
        }
        if (tipRules && !f.TooltipStable) return; // tooltip still changing: this frame does not count
        _dimCount++;
        if (_dimCount < o.ConfirmFrames) return;

        if (inFault && !_pendingClick)
        {
            ResetRun();
            _fault = (int)FaultReason.None;
            Move(GateState.Open, f.TimeMs, "recovered");
            return;
        }
        if (!_updateSeen) return;

        string why;
        if (tipRules)
        {
            double refMs = !double.IsNaN(_firstTipMs) ? _firstTipMs : _firstLitMs;
            if (_stableCount < o.TooltipStableFrames || double.IsNaN(refMs)) return;
            if (f.TimeMs - refMs < o.EffectiveSettleMs) return;
            why = "tooltip settled";
        }
        else
        {
            why = "flash ended";
        }
        _pendingClick = false;
        EmitTiming(f.TimeMs, "open");
        ResetRun();
        _fault = (int)FaultReason.None;
        Move(GateState.Open, f.TimeMs, why);
    }
}
