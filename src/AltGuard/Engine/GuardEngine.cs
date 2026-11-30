using System.Collections.Concurrent;
using System.Diagnostics;
using AltGuard.Capture;
using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Core.Imaging;
using AltGuard.Core.Logging;
using AltGuard.Native;

namespace AltGuard.Engine;

/// <summary>
/// Capture + classification thread. Owns the capturers, classifier, change detector and gate bookkeeping.
/// Never sends input anywhere; it only reads two small screen regions.
/// </summary>
internal sealed class GuardEngine : IDisposable
{
    private const int RingSize = 4;

    private readonly ClickGate _gate;
    private readonly DecisionLog _log;
    private readonly string _logPath;
    private readonly SynchronizationContext _ui;
    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly AutoResetEvent _clickEvent = new(false);
    private readonly RegionCapturer _slotCap = new();
    private readonly RegionCapturer _tipCap = new();
    private readonly RegionCapturer _unionCap = new();
    private readonly RegionCapturer _anchorCap = new();
    private AnchorMatcher? _anchorMatcher;
    private bool _prevSlotUnknown = true;
    private long _lastPausedPassed;
    private PixelBuffer? _slotBuf, _tipBuf;
    private double _diffRunStartMs = double.NaN;
    private int _fpsFrames;
    private double _fpsStartMs;
    private bool _lastUnion;
    private readonly ChangeDetector _detector = new();
    private readonly FlashMeasurer _measurer = new();
    private readonly ClickRecorder _recorder = new();
    private readonly PixelBuffer?[] _ring = new PixelBuffer?[RingSize];
    private readonly double[] _ringTime = new double[RingSize];
    private int _ringHead = -1;
    private Thread? _thread;
    private System.Threading.Timer? _flushTimer;
    private volatile bool _stop;
    private EngineSnapshot _snapshot = EngineSnapshot.Empty;

    private Settings _settings = new();
    private CalibrationProfile? _profile;
    private SlotClassifier? _classifier;
    private long _lastSeq;
    private long _lastPassed, _lastSwallowed;
    private double[] _flashArr = Array.Empty<double>();
    private string? _error;

    // Sampling
    private bool _sampling;
    private bool _sampleLit;
    private readonly SampleAccumulator _sampleAcc = new();
    private Action<bool, SampleData?>? _sampleDone;
    private double _sampleEnd;
    private bool _anchorSampling;
    private RectI _anchorSampleRect;
    private double _anchorSampleEnd;
    private readonly SampleAccumulator _anchorAcc = new();
    private Action<RectI, SampleData?>? _anchorSampleDone;

    // Stability ring (last 3 s of classified frames, no per-frame allocation)
    private const int StabCapacity = 4096;
    private const double StabWindowMs = 3000;
    private readonly double[] _stabTime = new double[StabCapacity];
    private readonly float[] _stabConf = new float[StabCapacity];
    private readonly float[] _stabDist = new float[StabCapacity];
    private readonly bool[] _stabUnknown = new bool[StabCapacity];
    private int _stabHead = -1, _stabCount;

    // Preview double buffers
    private readonly PixelBuffer?[] _slotPrev = new PixelBuffer?[2];
    private readonly PixelBuffer?[] _tipPrev = new PixelBuffer?[2];
    private int _prevIdx;
    private double _lastPreviewMs;
    private PixelBuffer? _curSlotPrev, _curTipPrev;
    private double _lastCaptureMs;

    public GuardEngine(ClickGate gate, DecisionLog log, string logPath, SynchronizationContext ui)
    {
        _gate = gate;
        _log = log;
        _logPath = logPath;
        _ui = ui;
        _gate.Transitioned += OnTransition;
        _gate.FlashEnded += OnFlashEnded;
        _gate.ClickResolved += OnClickResolved;
        _gate.HighlightLagObserved += OnHighlightLag;
    }

    public ClickGate Gate => _gate;
    public DecisionLog Log => _log;
    public AutoResetEvent ClickEvent => _clickEvent;
    public EngineSnapshot Snapshot => Volatile.Read(ref _snapshot);

    /// <summary>Raised on the UI synchronization context when the gate enters Locked.</summary>
    public event Action? LockedEntered;

    /// <summary>Raised on the UI synchronization context when a match taught the gate a larger highlight lag: (profile name, lag ms).</summary>
    public event Action<string, double>? HighlightLagLearned;

    public void Start()
    {
        if (_thread != null) return;
        _stop = false;
        _thread = new Thread(Loop) { Name = "AltGuard.Engine", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _flushTimer = new System.Threading.Timer(_ => _log.FlushToFile(_logPath), null, 1000, 1000);
    }

    public void Stop()
    {
        var t = _thread;
        if (t == null) return;
        _stop = true;
        _clickEvent.Set();
        t.Join(2000);
        _thread = null;
        _flushTimer?.Dispose();
        _flushTimer = null;
        _log.FlushToFile(_logPath);
    }

    public void Dispose()
    {
        Stop();
        _slotCap.Dispose();
        _tipCap.Dispose();
        _unionCap.Dispose();
        _anchorCap.Dispose();
        _recorder.Dispose();
    }

    // ------------------------------------------------------------------ commands (any thread)

    private void Post(Action a)
    {
        _commands.Enqueue(a);
        _clickEvent.Set();
    }

    public void Arm() => Post(() =>
    {
        _detector.Reset(null);
        _gate.Arm(Clock.NowMs());
    });

    public void Disarm() => Post(() =>
    {
        _detector.Reset(null);
        _gate.Disarm(Clock.NowMs());
    });

    public void Unlock() => Post(() =>
    {
        _detector.Reset(null);
        _gate.Unlock(Clock.NowMs());
    });

    /// <summary>Used by global exception handlers: swallows until the user disarms.</summary>
    public void EmergencyFault(string why) => Post(() => _gate.ForceFault(Clock.NowMs(), FaultReason.Unreadable, why));

    public void SetProfile(CalibrationProfile? profile) => Post(() =>
    {
        var np = profile?.Clone();
        // The learned lag only ever grows here; clearing it goes through ResetLearnedLag.
        if (np != null && _profile != null && np.Name == _profile.Name && _profile.ObservedHighlightLagMs > np.ObservedHighlightLagMs)
            np.ObservedHighlightLagMs = _profile.ObservedHighlightLagMs;
        _profile = np;
        RebuildClassifier();
        ApplyOptions();
        _detector.Reset(null);
    });

    /// <summary>Clears the learned highlight lag of the active profile (the settle floor falls back to TooltipSettleMs).</summary>
    public void ResetLearnedLag() => Post(() =>
    {
        if (_profile != null) _profile.ObservedHighlightLagMs = 0;
        ApplyOptions();
        _log.Add(Clock.NowMs(), _gate.State.ToString(), "", 0, 0, "learned highlight lag reset (floor now " + F0(_gate.Options.EffectiveSettleMs) + "ms)");
    });

    public void ApplySettings(Settings s) => Post(() =>
    {
        _settings = s.Clone();
        RebuildClassifier();
        ApplyOptions();
    });

    public void RequestSample(bool lit, Action<bool, SampleData?> done) => Post(() =>
    {
        if (_profile?.SlotRect is not { IsValid: true })
        {
            PostSampleResult(done, lit, null);
            return;
        }
        _sampling = true;
        _sampleLit = lit;
        _sampleAcc.Reset();
        _sampleDone = done;
        _sampleEnd = Clock.NowMs() + Math.Max(100, _settings.SampleDurationMs);
    });

    /// <summary>
    /// Records the window anchor: captures <paramref name="rect"/> every frame for SampleDurationMs and returns the envelope
    /// (null when nothing could be captured). The caller stores rect and envelope in the profile. Used while disarmed.
    /// </summary>
    public void RequestAnchorSample(RectI rect, Action<RectI, SampleData?> done) => Post(() =>
    {
        if (!rect.IsValid)
        {
            _ui.Post(_ => done(rect, null), null);
            return;
        }
        _anchorSampling = true;
        _anchorSampleRect = rect;
        _anchorAcc.Reset();
        _anchorSampleDone = done;
        _anchorSampleEnd = Clock.NowMs() + Math.Max(100, _settings.SampleDurationMs);
    });

    /// <summary>Abandons a running sample without calling its callback.</summary>
    public void CancelSample() => Post(() =>
    {
        _anchorSampling = false;
        _anchorSampleDone = null;
        _anchorAcc.Reset();
        _sampling = false;
        _sampleDone = null;
        _sampleAcc.Reset();
    });

    /// <summary>Records the next <paramref name="clicks"/> passed clicks (frames for 1 s each) to the debug folder.</summary>
    public void StartRecording(int clicks) => Post(() => _recorder.Start(clicks));

    public void StopRecording() => Post(() => _recorder.Stop());

    public bool Recording => _recorder.Active;

    public string RecorderStatus => _recorder.Status;

    public void StartMeasure() => Post(() =>
    {
        _measurer.Start();
        _flashArr = Array.Empty<double>();
        ApplyOptions();
    });

    public void StopMeasure() => Post(() =>
    {
        _measurer.Stop();
        ApplyOptions();
    });

    // ------------------------------------------------------------------ engine thread

    private void ApplyOptions()
    {
        var o = new GateOptions
        {
            MatchHoldMs = _settings.MatchHoldMs,
            TimeoutMs = _settings.TimeoutMs,
            MatchLockMs = _settings.MatchLockMs,
            ConfirmFrames = _settings.ConfirmFrames,
            TooltipSettleMs = _settings.TooltipSettleMs,
            TooltipStableFrames = _settings.TooltipStableFrames,
            ObservedHighlightLagMs = _profile?.ObservedHighlightLagMs ?? 0,
            StaleFrameMs = _settings.StaleFrameMs,
            PauseEnabled = _settings.PauseWhenWindowClosed && _anchorMatcher != null,
            PauseDelayMs = _settings.PauseDelayMs,
            PauseHoverSettleMs = _settings.PauseHoverSettleMs,
        };
        o.Validate();
        if (_measurer.Active)
        {
            // While measuring, a long flash must not be mistaken for a match: use a longer hold.
            double raised = Math.Max(o.MatchHoldMs, Math.Min(1000, o.TimeoutMs - 100));
            o.MatchHoldMs = raised;
        }
        _gate.Options = o;
        _detector.ConfirmFrames = Math.Max(1, o.ConfirmFrames);
        _detector.ThresholdPercent = _settings.ChangeThresholdPercent;
        _detector.PixelDelta = _settings.ChangePixelDelta;
    }

    private void RebuildClassifier()
    {
        _classifier = _profile?.BuildClassifier(_settings);
        _anchorMatcher = _profile?.BuildAnchorMatcher(_settings.EnvelopeMargin);
        _stabCount = 0;
        _stabHead = -1;
    }

    private void OnTransition(GateTransition tr)
    {
        _log.Add(tr.TimeMs, tr.To.ToString(), "", 0, 0, tr.From + " -> " + tr.To + ": " + tr.Reason);
        if (tr.To == GateState.Locked)
        {
            var h = LockedEntered;
            if (h != null) _ui.Post(_ => h(), null);
        }
    }

    private void OnFlashEnded(double ms)
    {
        _log.Add(Clock.NowMs(), _gate.State.ToString(), "", 0, 0, "flash ended: " + ms.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " ms");
        if (_measurer.Active)
        {
            _measurer.Add(ms);
            _flashArr = _measurer.Samples.ToArray();
        }
    }

    private static string F0(double v) => Math.Round(v).ToString("F0", System.Globalization.CultureInfo.InvariantCulture);

    private void OnClickResolved(ClickTiming t)
        => _log.Add(Clock.NowMs(), _gate.State.ToString(), "", 0, 0, t.Format());

    private void OnHighlightLag(double lagMs, double floorMs)
    {
        var prof = _profile;
        if (prof != null && lagMs > prof.ObservedHighlightLagMs) prof.ObservedHighlightLagMs = lagMs;
        _log.Add(Clock.NowMs(), _gate.State.ToString(), "", 0, 0, "highlight lag " + F0(lagMs) + "ms (floor now " + F0(floorMs) + "ms)");
        if (prof != null)
        {
            string name = prof.Name;
            _ui.Post(_ => HighlightLagLearned?.Invoke(name, lagMs), null);
        }
    }

    private void PostSampleResult(Action<bool, SampleData?> done, bool lit, SampleData? data)
        => _ui.Post(_ => done(lit, data), null);

    private void Loop()
    {
        NativeMethods.timeBeginPeriod(1);
        try
        {
            while (!_stop)
            {
                try
                {
                    while (_commands.TryDequeue(out var cmd)) cmd();
                    Step();
                }
                catch (Exception ex)
                {
                    _error = ex.GetType().Name + ": " + ex.Message;
                    _log.Add(Clock.NowMs(), _gate.State.ToString(), "", 0, 0, "ENGINE ERROR " + ex);
                    try { _gate.ForceFault(Clock.NowMs(), FaultReason.Unreadable, "engine error"); }
                    catch (Exception) { /* gate stays in its current (blocking or stale) state */ }
                    Thread.Sleep(20);
                }
                int interval = _gate.State == GateState.Disarmed ? 33 : Math.Max(1, (int)_settings.PollIntervalMs);
                _clickEvent.WaitOne(interval);
            }
        }
        finally
        {
            NativeMethods.timeEndPeriod(1);
        }
    }

    private void Step()
    {
        double t = Clock.NowMs();
        long c0 = Stopwatch.GetTimestamp();
        var prof = _profile;
        CaptureFrame(prof, out bool slotOk, out bool tipOk, out PixelBuffer? slotBuf, out PixelBuffer? tipBuf);
        _lastCaptureMs = (Stopwatch.GetTimestamp() - c0) * 1000.0 / Stopwatch.Frequency;
        bool hasTip = prof?.TooltipRect is { IsValid: true };
        double slotCaptureStartMs = slotBuf != null ? t : double.NaN;

        if (tipBuf != null)
        {
            _ringHead = (_ringHead + 1) % RingSize;
            var slot = _ring[_ringHead];
            if (slot == null || slot.Width != tipBuf.Width || slot.Height != tipBuf.Height)
                _ring[_ringHead] = slot = new PixelBuffer(tipBuf.Width, tipBuf.Height);
            slot.CopyFrom(tipBuf);
            _ringTime[_ringHead] = t;
        }

        long seq = _gate.ClickSequence;
        if (seq != _lastSeq)
        {
            _lastSeq = seq;
            double ct = _gate.ClickTimeMs;
            PixelBuffer? baseline = null;
            double best = double.NegativeInfinity;
            for (int i = 0; i < RingSize; i++)
            {
                var b = _ring[i];
                if (b != null && _ringTime[i] < ct && _ringTime[i] > best)
                {
                    best = _ringTime[i];
                    baseline = b;
                }
            }
            _detector.Reset(baseline);
            _diffRunStartMs = double.NaN;
            _log.Add(ct, "Waiting", "", 0, 0, "click passed (baseline " + (baseline == null ? "none" : "ok") + ")");
            _recorder.OnClick(ct);
        }

        SlotReading reading = new(SlotClass.Unknown, 0, double.NaN, double.NaN);
        if (slotBuf != null && _classifier != null) reading = _classifier.Classify(slotBuf);
        var anchor = CaptureAnchor(prof);
        _prevSlotUnknown = reading.Class == SlotClass.Unknown;
        if (_classifier != null) PushStability(t, slotBuf != null ? reading : new SlotReading(SlotClass.Unknown, 0, double.NaN, double.NaN));

        double score = 0;
        bool changed = false;
        bool tipStable = false;
        if (tipBuf != null)
        {
            var cr = _detector.Update(tipBuf);
            score = cr.Score;
            changed = cr.StableChanged;
            tipStable = cr.FrameStable;
            if (_detector.HasBaseline && cr.Score >= _detector.ThresholdPercent)
            {
                if (double.IsNaN(_diffRunStartMs)) _diffRunStartMs = t;
            }
            else
            {
                _diffRunStartMs = double.NaN;
            }
        }
        else
        {
            _detector.InvalidatePrevious();
            _diffRunStartMs = double.NaN;
        }

        HandleSampling(slotBuf, t);
        HandleAnchorSampling(prof, t);

        var obs = new FrameObservation(t, reading.Class, reading.Confidence, changed, score, tipStable, hasTip, _diffRunStartMs, anchor, slotCaptureStartMs);
        _gate.OnFrame(obs);
        _recorder.Record(t, slotBuf, tipBuf, prof?.SlotRect, reading, score, _gate.State);

        var st = _gate.State;
        if (st == GateState.Arming || st == GateState.Waiting || st == GateState.Settling || st == GateState.Fault)
            _log.Add(t, st.ToString(), reading.Class.ToString(), reading.Confidence, score,
                (changed ? "tooltip changed" : "") + (hasTip && !tipStable ? (changed ? " " : "") + "[tip moving]" : ""));

        _fpsFrames++;
        if (t - _fpsStartMs >= 5000)
        {
            if (_fpsStartMs > 0 && st != GateState.Disarmed)
                _log.Add(t, st.ToString(), "", 0, 0, "capture fps " + (_fpsFrames * 1000.0 / (t - _fpsStartMs)).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + (_lastUnion ? " (single capture)" : " (split capture)"));
            _fpsFrames = 0;
            _fpsStartMs = t;
        }

        long passed = _gate.PassedClicks, swallowed = _gate.SwallowedClicks;
        if (swallowed != _lastSwallowed)
        {
            _log.Add(t, st.ToString(), "", 0, 0, "swallowed " + (swallowed - _lastSwallowed) + " click(s) (stale: " + _gate.StaleSwallows + ")");
            _lastSwallowed = swallowed;
        }
        if (passed != _lastPassed) _lastPassed = passed;
        long pausedPassed = _gate.PausedPassedClicks;
        if (pausedPassed != _lastPausedPassed)
        {
            _log.Add(t, st.ToString(), "", 0, 0, "passed " + (pausedPassed - _lastPausedPassed) + " click(s) while paused (window closed)");
            _lastPausedPassed = pausedPassed;
        }

        if (t - _lastPreviewMs >= 33)
        {
            _lastPreviewMs = t;
            _prevIdx ^= 1;
            _curSlotPrev = CopyPreview(_slotPrev, slotBuf);
            _curTipPrev = CopyPreview(_tipPrev, tipBuf);
        }

        double? suggestion = _measurer.SuggestedHoldMs(_settings.PollIntervalMs);
        var snap = new EngineSnapshot(
            st, _gate.Fault, _gate.StatusText, reading, score, changed,
            _flashArr, suggestion, passed, swallowed, _gate.StaleSwallows,
            _lastCaptureMs, slotOk && (tipOk || prof?.TooltipRect == null), _measurer.Active, _sampling,
            _curSlotPrev, _curTipPrev, _error, ComputeStability(t), _gate.IsIdle);
        Volatile.Write(ref _snapshot, snap);
    }

    /// <summary>
    /// Captures the window anchor, but only when the gate could use it: the previous frame's slot reading was Unknown, or the gate
    /// is Paused (each BitBlt waits for vsync, so no extra capture while the user hovers the item and crafts). Never in Disarmed,
    /// Waiting, Settling or ClickPending. A failed capture reports NotCaptured, which never pauses.
    /// </summary>
    private AnchorState CaptureAnchor(CalibrationProfile? prof)
    {
        var m = _anchorMatcher;
        if (m == null || !_gate.Options.PauseEnabled || prof?.AnchorRect is not { IsValid: true } r) return AnchorState.NotCaptured;
        var st = _gate.State;
        bool eligible = st == GateState.Paused
            || (_prevSlotUnknown && (st == GateState.Arming || st == GateState.Open || st == GateState.Fault || st == GateState.Locked || st == GateState.Released));
        if (!eligible) return AnchorState.NotCaptured;
        if (!_anchorCap.Capture(r) || _anchorCap.Buffer is not { } buf) return AnchorState.NotCaptured;
        return m.Classify(buf);
    }

    /// <summary>
    /// Captures the slot and tooltip regions. When both exist and their bounding box is at most 4x the sum of their areas
    /// it is captured with ONE BitBlt (each BitBlt waits for vsync, so two doubled the frame time) and the two regions are
    /// copied row by row into reused buffers; otherwise (or when that capture fails) each region gets its own BitBlt.
    /// </summary>
    private void CaptureFrame(CalibrationProfile? prof, out bool slotOk, out bool tipOk, out PixelBuffer? slotBuf, out PixelBuffer? tipBuf)
    {
        RectI? sr = prof?.SlotRect is { IsValid: true } a ? a : null;
        RectI? tr = prof?.TooltipRect is { IsValid: true } b ? b : null;
        slotOk = tipOk = false;
        slotBuf = tipBuf = null;
        _lastUnion = false;

        if (sr is RectI s && tr is RectI t)
        {
            int x0 = Math.Min(s.X, t.X), y0 = Math.Min(s.Y, t.Y);
            int x1 = Math.Max(s.X + s.W, t.X + t.W), y1 = Math.Max(s.Y + s.H, t.Y + t.H);
            var u = new RectI(x0, y0, x1 - x0, y1 - y0);
            long unionArea = (long)u.W * u.H;
            long sumArea = (long)s.W * s.H + (long)t.W * t.H;
            if (unionArea <= 4 * sumArea && _unionCap.Capture(u))
            {
                var src = _unionCap.Buffer!;
                _slotBuf = CopyRegion(src, u, s, _slotBuf);
                _tipBuf = CopyRegion(src, u, t, _tipBuf);
                slotBuf = _slotBuf;
                tipBuf = _tipBuf;
                slotOk = tipOk = true;
                _lastUnion = true;
                return;
            }
        }
        if (sr is RectI s2 && _slotCap.Capture(s2)) { slotOk = true; slotBuf = _slotCap.Buffer; }
        if (tr is RectI t2 && _tipCap.Capture(t2)) { tipOk = true; tipBuf = _tipCap.Buffer; }
    }

    /// <summary>Copies <paramref name="r"/> out of the capture of <paramref name="union"/> into <paramref name="dst"/> (reallocated only when the size changes).</summary>
    private static PixelBuffer CopyRegion(PixelBuffer src, RectI union, RectI r, PixelBuffer? dst)
    {
        if (dst == null || dst.Width != r.W || dst.Height != r.H) dst = new PixelBuffer(r.W, r.H);
        int rowBytes = r.W * 4;
        for (int y = 0; y < r.H; y++)
        {
            int srcOff = ((r.Y - union.Y + y) * union.W + (r.X - union.X)) * 4;
            Buffer.BlockCopy(src.Bgra, srcOff, dst.Bgra, y * rowBytes, rowBytes);
        }
        return dst;
    }

    private PixelBuffer? CopyPreview(PixelBuffer?[] pair, PixelBuffer? src)
    {
        if (src == null) return null;
        var dst = pair[_prevIdx];
        if (dst == null || dst.Width != src.Width || dst.Height != src.Height)
            pair[_prevIdx] = dst = new PixelBuffer(src.Width, src.Height);
        dst.CopyFrom(src);
        return dst;
    }

    private void PushStability(double t, SlotReading r)
    {
        _stabHead = (_stabHead + 1) % StabCapacity;
        if (_stabCount < StabCapacity) _stabCount++;
        double best = Math.Min(r.DistLit, r.DistDim);
        _stabTime[_stabHead] = t;
        _stabConf[_stabHead] = (float)r.Confidence;
        _stabDist[_stabHead] = double.IsNaN(best) ? 255f : (float)best;
        _stabUnknown[_stabHead] = r.Class == SlotClass.Unknown;
    }

    private StabilityStats ComputeStability(double now)
    {
        int frames = 0, unknown = 0;
        double minConf = 1, maxDist = 0;
        for (int n = 0; n < _stabCount; n++)
        {
            int i = (_stabHead - n + StabCapacity) % StabCapacity;
            if (now - _stabTime[i] > StabWindowMs) break;
            frames++;
            if (_stabUnknown[i]) unknown++;
            if (_stabConf[i] < minConf) minConf = _stabConf[i];
            if (_stabDist[i] > maxDist) maxDist = _stabDist[i];
        }
        return frames == 0 ? new StabilityStats(0, 0, 0, 0) : new StabilityStats(frames, unknown, minConf, maxDist);
    }

    private void HandleAnchorSampling(CalibrationProfile? prof, double t)
    {
        if (!_anchorSampling) return;
        var done = _anchorSampleDone;
        if (done == null) { _anchorSampling = false; return; }
        var rect = _anchorSampleRect;
        if (_anchorCap.Capture(rect) && _anchorCap.Buffer is { } buf)
        {
            if (_anchorAcc.Count > 0 && (_anchorAcc.Width != buf.Width || _anchorAcc.Height != buf.Height)) _anchorAcc.Reset();
            _anchorAcc.Add(buf);
        }
        if (t < _anchorSampleEnd) return;

        _anchorSampling = false;
        _anchorSampleDone = null;
        SampleData? data = null;
        if (_anchorAcc.Count > 0)
        {
            _anchorAcc.Build(out var mean, out var min, out var max);
            data = SampleData.FromEnvelope(mean, min, max);
        }
        _anchorAcc.Reset();
        _ui.Post(_ => done(rect, data), null);
    }

    private void HandleSampling(PixelBuffer? slotBuf, double t)
    {
        if (!_sampling) return;
        var done = _sampleDone;
        if (done == null) { _sampling = false; return; }
        if (slotBuf != null)
        {
            if (_sampleAcc.Count > 0 && (_sampleAcc.Width != slotBuf.Width || _sampleAcc.Height != slotBuf.Height))
                _sampleAcc.Reset();
            _sampleAcc.Add(slotBuf);
        }
        if (t < _sampleEnd) return;

        _sampling = false;
        _sampleDone = null;
        if (_sampleAcc.Count == 0)
        {
            PostSampleResult(done, _sampleLit, null);
            return;
        }
        _sampleAcc.Build(out var mean, out var min, out var max);
        _sampleAcc.Reset();
        var data = SampleData.FromEnvelope(mean, min, max);
        if (_profile != null)
        {
            if (_sampleLit) _profile.LitSample = data; else _profile.DimSample = data;
            RebuildClassifier();
        }
        PostSampleResult(done, _sampleLit, data);
    }
}
