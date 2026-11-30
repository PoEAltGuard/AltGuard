# AltGuard – Implementation Plan

Environment: .NET SDK 9.0.316 installed, runtimes 8.0.29 (NETCore + WindowsDesktop). Target **net8.0** / **net8.0-windows**.
Write WinForms UI in plain code (no `.Designer.cs`/`.resx`). Nullable enabled, warnings clean. No TODOs, no placeholders.

## HARD CONSTRAINTS (verify before finishing)
- Never send input: no `SendInput`, `mouse_event`, `keybd_event`, `PostMessage`/`SendMessage` to other windows, no `ReadProcessMemory`, no packet capture. Grep the code at the end to prove it.
- Only: BitBlt small screen regions, swallow physical left clicks in a WH_MOUSE_LL hook, `Clipboard.SetText` from a GUI button.
- Fail closed everywhere: when in doubt, swallow.

## Solution layout
```
AltGuard.sln
src/AltGuard.Core/        net8.0 class library, NO WinForms/Win32. Pure + testable.
  Imaging/PixelBuffer.cs        sealed class: int Width, Height; byte[] Bgra (len W*H*4, stride W*4); Clone(); CopyFrom(PixelBuffer).
  Imaging/SlotClassifier.cs     enum SlotClass { Unknown, Dim, Lit }; readonly record struct SlotReading(SlotClass Class, double Confidence, double DistLit, double DistDim);
  Imaging/ChangeDetector.cs
  Gate/GateState.cs             enum GateState { Disarmed, Arming, Open, ClickPending, Waiting, Settling, Locked, Released, Fault, Paused }; enum FaultReason { None, Timeout, Unreadable, StaleCapture }
  Gate/GateOptions.cs
  Gate/FrameObservation.cs      readonly record struct FrameObservation(double TimeMs, SlotClass Slot, double Confidence, bool TooltipChanged, double ChangeScore)
  Gate/ClickGate.cs
  Gate/FlashMeasurer.cs
  Logging/DecisionLog.cs
  Config/AppConfig.cs, Settings.cs, CalibrationProfile.cs, Preset.cs, ConfigStore.cs, HotkeySpec.cs
src/AltGuard/             net8.0-windows WinExe, UseWindowsForms, ApplicationHighDpiMode=PerMonitorV2, AllowUnsafeBlocks ok.
  Program.cs
  Native/NativeMethods.cs
  Input/MouseHook.cs, Input/HotkeyManager.cs
  Capture/RegionCapturer.cs
  Engine/GuardEngine.cs, Engine/EngineSnapshot.cs
  UI/MainForm.cs, UI/PresetDialog.cs, UI/RegionSelectForm.cs, UI/OverlayForm.cs, UI/ImageUtil.cs
tests/AltGuard.Tests/     net8.0 xUnit, references Core only.
README.md
```
Publish: `dotnet publish src/AltGuard -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true` (also document self-contained variant). Config path = `Path.Combine(AppContext.BaseDirectory, "altguard.json")` (works in single-file).

## Core: classifiers

### SlotClassifier
- Ctor `(PixelBuffer litSample, PixelBuffer dimSample, double tolerance, double minConfidence)`. Samples must match frame size, else `Classify` returns Unknown.
- Distance = mean absolute difference over R,G,B (0..255 scale) between frame and sample, sampling every 2nd pixel in x and y (fast; for regions < 400 px total use every pixel). Use spans / unsafe-free tight loops, no LINQ, no allocations per call.
- best = min(dLit, dDim), other = max. Confidence = (other − best) / max(other + best, 1e-6) in [0,1].
- Unknown if best > tolerance OR confidence < minConfidence. Else class of best.
- Static `double Separation(lit, dim)` = distance between samples (shown in calibration; warn if < 8).
- Static `PixelBuffer Average(IReadOnlyList<PixelBuffer>)` for sampling 5 frames.

### ChangeDetector
- `double Score(PixelBuffer baseline, PixelBuffer frame, int pixelDelta)` = percentage (0..100) of pixels whose luma (`(299R+587G+114B)/1000`) differs by more than `pixelDelta` (default 24). Size mismatch → 100.
- Stateful part: `Reset(PixelBuffer? baseline)`; `ChangeResult Update(PixelBuffer frame)` returns `(double Score, bool StableChanged)`. StableChanged = the last `ConfirmFrames` consecutive frames each scored ≥ `ThresholdPercent` vs baseline AND each consecutive pair of those frames differ from each other by < `ThresholdPercent` (i.e. a new *stable* image, not a transient). Null baseline → Score 0, StableChanged false (tooltip backup disabled for that click). Keeps an internal copy of the previous frame (reused buffer, no per-frame allocation).

## Core: ClickGate (most important — exact rules)

Time is `double` milliseconds. `GateOptions { MatchHoldMs=250, TimeoutMs=1500, ConfirmFrames=2, TooltipSettleMs=250, StaleFrameMs=250 }`; `Validate()` clamps so MatchHoldMs < TimeoutMs, ConfirmFrames ≥ 1.

Threading contract (document in XML comments): `TryPassClick` and the read-only properties may be called from the hook thread; everything else only from the single engine thread. State stored in a `volatile int`; the only hook-side transition is `Open → ClickPending` via `Interlocked.CompareExchange`; every engine-side transition **out of Open** also uses CAS (if the CAS fails a click won the race → process the frame under the new state next frame).

Public API:
```
GateState State { get; }  FaultReason Fault { get; }  string StatusText { get; }
long ClickSequence { get; }  double ClickTimeMs { get; }  double LastFrameTimeMs { get; }
GateOptions Options { get; set; }
event Action<GateTransition>? Transitioned;      // record GateTransition(double TimeMs, GateState From, GateState To, string Reason)
event Action<double>? FlashEnded;                // flash duration ms
bool TryPassClick(double nowMs)   // hook thread
void Arm(double nowMs); void Disarm(double nowMs); void Unlock(double nowMs);
void OnFrame(in FrameObservation f)
```
Rules:
- **TryPassClick**: Disarmed → true (no transition). If State != Open → false. If `nowMs − LastFrameTimeMs > StaleFrameMs` → false (stale info, also counted in `StaleSwallows`). CAS Open→ClickPending; on success write ClickTimeMs, increment ClickSequence (Interlocked), then `Volatile.Write` state = Waiting, return true. On CAS failure → false. Counters `PassedClicks`, `SwallowedClicks` via Interlocked. No allocation, no events, no locks in this method.
- Engine thread: `OnFrame` first sets LastFrameTimeMs = f.TimeMs, then dispatches on state. ClickPending is treated as "not yet ready": do nothing this frame.
- **Arm** → Arming (reset counters, pending click = none). **Disarm** → Disarmed from anywhere. **Unlock** → from Locked or Fault → Arming (ignored otherwise).
- **Arming**: LIT run lasting ≥ MatchHoldMs → Locked ("lit on arm"). DIM for ConfirmFrames consecutive frames → Open. Unknown resets counters. If unresolved for TimeoutMs → Fault(Unreadable).
- **Open**: LIT frame → CAS to Settling with updateSeen=true, viaFlash=true, litRunStart=f.TimeMs ("unexpected lit"). Unknown → CAS to Fault(Unreadable), no pending click. DIM → stay.
- **Waiting** (entered at ClickTimeMs): ignore frames with `TimeMs < ClickTimeMs` except timeout check. LIT → Settling via flash (litRunStart = f.TimeMs). Else TooltipChanged → Settling via tooltip (tooltipChangeMs = f.TimeMs, updateSeen). Unknown → Fault(Unreadable) with pending click *unconfirmed*. `TimeMs − enteredMs > TimeoutMs` → Fault(Timeout), pending unconfirmed.
- **Settling** (enteredMs = when entered): 
  - LIT: if litRunStart null → litRunStart = TimeMs; dimCount = 0; if `TimeMs − litRunStart ≥ MatchHoldMs` → Locked (raise transition reason "match: lit Xms").
  - DIM: if litRunStart != null → raise FlashEnded(TimeMs − litRunStart), litRunStart = null; dimCount++; Open when dimCount ≥ ConfirmFrames AND updateSeen AND (viaFlash OR `TimeMs − tooltipChangeMs ≥ TooltipSettleMs`).
  - Unknown → Fault(Unreadable) keeping updateSeen state.
  - `TimeMs − enteredMs > TimeoutMs` → Fault(Timeout) keeping updateSeen state.
- **Fault**: same as Settling logic but with **no timeout**, plus: if no update has been seen for the pending click, a LIT frame starts a LIT run (marks updateSeen, viaFlash) and `TooltipChanged` marks updateSeen (tooltip path). Open only when DIM ConfirmFrames AND (no pending click OR updateSeen with the settle rule). LIT for MatchHoldMs → Locked. If a pending click never gets confirmed, stay in Fault until user Unlock (→ Arming). (Fault with no pending click — e.g. Unknown while Open — recovers on ConfirmFrames DIM.)
- **Locked**: ignore frames; only Unlock/Disarm leave it.
- Every transition raises `Transitioned` (on engine thread only, never from TryPassClick — the hook-side Open→Waiting is reported by the engine when it sees a new ClickSequence: raise Transitioned(ClickTimeMs, Open, Waiting, "click passed")).

### Window anchor and Paused (added later)
`CalibrationProfile.AnchorRect` + `AnchorSample` (min/max envelope, same format as the slot samples). `AnchorMatcher` classifies a captured anchor as Present (>= 90 % of pixels in the envelope widened by `EnvelopeMargin`), Absent (<= 50 %) or Ambiguous (in between, treated like Present). The engine captures the anchor only when the previous slot reading was Unknown or the gate is Paused and puts it in `FrameObservation.Anchor` (plus `SlotCaptureStartMs`). `Paused` is entered from Arming/Open/Fault/Locked/Released after `PauseDelayMs` of slot Unknown + anchor Absent (never from ClickPending/Waiting/Settling) and left to Arming on any readable slot or `ConfirmFrames` frames of anchor Present/Ambiguous. `PausedClickPolicy` (Core) holds the hook's pure pass/swallow rule: outside the danger zone pass, inside only when `PausedConfirmSlotCaptureMs >= lastMoveInZone + PauseHoverSettleMs`.

### FlashMeasurer
Collects FlashEnded durations while active. `Start()`, `Stop()`, `Add(double)`, `IReadOnlyList<double> Samples`, `double? SuggestedHoldMs(double pollIntervalMs)` = round up to 10 ms of `max + max(50, 0.25·max) + 2·pollInterval`; null if no samples. While measuring, engine uses effective MatchHoldMs = max(configured, min(1000, TimeoutMs − 100)) so a long flash can't be mistaken for a match/open (safer); README explains.

## Core: DecisionLog
Lock-free `ConcurrentQueue<LogEntry>` producer (engine thread), ring buffer of last 2000 entries for UI (`Snapshot()` returns array copy, guarded by a lock only on the consumer/flush side), `FlushToFile(path)` appends pending entries; file rotates at 1 MB to `.1` (keep one old file). `LogEntry(DateTime Utc, double TimeMs, string State, string Slot, double Confidence, double ChangeScore, string Message)` formatted as one tab-separated line. Engine logs: every transition, every FlashEnded, click passes/swallows (from counter deltas), and each frame while in Waiting/Settling/Fault/Arming (state, slot, conf, score).

## Core: Config (System.Text.Json, indented, camelCase)
- `Settings`: hotkeys (`HotkeyArm="F6"`, `HotkeyUnlock="F7"`, `HotkeyCalibrate="F8"`, `HotkeyOverlay="F9"`), TimeoutMs 1500, MatchHoldMs 250, TooltipSettleMs 250, SlotTolerance 30, MinConfidence 0.25, ChangeThresholdPercent 2.0, ChangePixelDelta 24, ConfirmFrames 2, PollIntervalMs 5, StaleFrameMs 250, SoundOnLock true, ShowOverlay true, GateOnlyOnPoeWindow true, PoeWindowClass "POEWindowClass", SampleDelaySeconds 3, ActiveProfile name. Use `[Category]`/`[Description]` attributes (System.ComponentModel – available in net8.0) so the PropertyGrid is self-explanatory.
- `CalibrationProfile`: Name, SlotRect, TooltipRect (record struct `RectI(int X,int Y,int W,int H)`), LitSample/DimSample as `SampleData { int Width, Height; string BgraBase64 }` (nullable).
- `Preset`: Name, Regex, Notes. `Preset.MaxRegexLength = 250`.
- `AppConfig { Settings, List<CalibrationProfile> Profiles, List<Preset> Presets }`.
- `ConfigStore`: Load(path) (missing/corrupt → defaults; corrupt file backed up as `.bad`), Save(path) atomically (write temp + File.Replace/Move), ExportPresets(path, list), ImportPresets(path) → list (accepts either a bare array or `{ presets: [...] }`).
- `HotkeySpec.TryParse("Ctrl+Shift+F7", out mods, out vkey)` — parse modifier names Ctrl/Alt/Shift/Win and key names: F1–F24, A–Z, 0–9, NumPad0–9, and names matching `System.Windows.Forms.Keys` enum *values copied as a small static table* (Core cannot reference WinForms; implement a table for F-keys, letters, digits, numpad, Insert, Delete, Home, End, PageUp, PageDown, Pause, Oem keys `` ` ``/OemTilde). Returns virtual-key code ints.

## Windows app

### RegionCapturer (BitBlt — chosen over Desktop Duplication: for two tiny regions it has lower setup cost, no device-lost handling, and ~1–3 ms per region; document in README)
- One `GetDC(IntPtr.Zero)` screen DC held for app lifetime; per region a memory DC + `CreateDIBSection` (32-bit top-down BGRA) sized to the rect; `BitBlt(..., SRCCOPY)` (NOT CAPTUREBLT). Copy pixels from DIB pointer into a reused `PixelBuffer` (Marshal.Copy). Alpha forced to 255. Recreate when rect changes. `IDisposable`. Returns false on BitBlt failure (→ engine feeds Unknown).

### MouseHook
- Dedicated thread (`Priority = Highest`, background) that calls `SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(null), 0)` and runs a `GetMessage` loop; stop via `PostThreadMessage(WM_QUIT)` (own thread only — this is not input to the game). Keep the delegate in a field (no GC).
- Callback: only WM_LBUTTONDOWN / WM_LBUTTONUP; everything else → `CallNextHookEx` immediately. Decision for DOWN: if gate Disarmed → pass. If `GateOnlyOnPoeWindow`: `WindowFromPoint(pt)` → `GetAncestor(GA_ROOT)` → compare class (cache: last root hwnd + bool result, refresh class name only when hwnd changes, `GetClassName` into a reused char buffer) — not PoE → pass. If gate-all mode: pass if root window belongs to our own process (`GetWindowThreadProcessId`). Otherwise `gate.TryPassClick(now)`; swallow (return 1) on false. Record `lastDownSwallowed`; UP mirrors the DOWN decision so the game never sees an unpaired button state. Nothing else in the callback: no logging, no allocation, no locks. Signal the engine `AutoResetEvent.Set()` after a passed click so capture runs immediately.
- now = `Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency` (shared `Clock.NowMs()` helper used by engine too).

### HotkeyManager
`RegisterHotKey` on the MainForm handle (`MOD_NOREPEAT`), WndProc dispatch WM_HOTKEY → actions; re-register on settings save; report failures (key already taken) in a MessageBox/status line.

### GuardEngine
- Owns capturer, classifier, change detector, gate, flash measurer, log. Capture thread (`AboveNormal`, `timeBeginPeriod(1)` at start / `timeEndPeriod` on stop).
- Loop: drain command queue (Arm/Disarm/Unlock/SetProfile/ApplySettings/Sample requests/StartMeasure/StopMeasure) → t = NowMs (taken immediately before capture) → capture slot + tooltip → keep a ring of the last 4 tooltip frames with timestamps → if `gate.ClickSequence` changed: baseline = newest ring frame with time < ClickTimeMs (none → null), `changeDetector.Reset(baseline)`, log "click passed" → classify slot (no samples → Unknown) → change detector update (only meaningful when a baseline exists) → `gate.OnFrame(...)` → publish snapshot → wait `clickEvent.WaitOne(interval)` where interval = PollIntervalMs when armed, 33 ms when disarmed.
- Frame buffers are reused; the preview snapshot copies into a separate double-buffered PixelBuffer pair only every ~33 ms (for UI), never per frame allocation.
- Sampling: "sample lit/dim" request → average next 5 slot frames → store into profile (base64) → rebuild classifier → callback to UI via `SynchronizationContext.Post` (never Invoke/Send from engine thread).
- Publishes `EngineSnapshot` (immutable record: state, fault, statusText, slot reading, change score, flash samples, suggestion, counters, last capture ms, preview buffers) via `Volatile.Write`; UI reads on a 30 Hz WinForms Timer.
- Fires `LockedEntered` → UI posts sound (`SystemSounds.Hand.Play()`) if enabled.
- Background log flush every 1 s to `altguard.log` next to exe.

### UI
- **MainForm**: top status bar (big colored label: DISARMED gray / ARMED-OPEN green / WAITING, SETTLING yellow / LOCKED red / UNKNOWN orange; Arming shows "SETTLING (arming)", Fault shows "UNKNOWN – timeout/unreadable/stale – press <unlock>"), Arm/Disarm button, Unlock button, profile combo. TabControl:
  - *Presets*: ListView (Name, Regex, Chars, Notes); rows with > 250 chars in red; buttons Add, Edit, Delete (confirm), Duplicate, Copy (Clipboard.SetText, status "Copied N chars", warning if > 250), Import, Export. Double-click = edit. PresetDialog with live "N / 250" counter turning red.
  - *Calibration*: profile Add/Rename/Duplicate/Delete; "Select slot region", "Select tooltip region" (countdown SampleDelaySeconds so the user can hover the item first, then freeze a screenshot of the virtual screen and open RegionSelectForm); two PictureBoxes (nearest-neighbour zoom) with live previews; "Sample LIT", "Sample DIM" (same countdown, shown on button text); readouts: classification + confidence, dLit/dDim, sample separation (warning < 8), change score, capture time ms; "Measure flash" toggle (auto-arms), list of measured flashes, suggested hold, "Apply suggestion" button.
  - *Settings*: PropertyGrid on a clone of Settings + Save/Revert buttons; Save applies to engine, re-registers hotkeys, persists.
  - *Log*: read-only multiline TextBox refreshed at 4 Hz with last 300 entries (only when tab visible), "Open log file" button (opens with `Process.Start` of explorer/notepad — this is opening a file, not input).
  - Hotkeys: Arm/disarm toggles; Unlock; Calibrate = restore/show window, select Calibration tab, activate; Overlay toggles overlay.
  - Closing: disarm, stop hook, save config.
- **RegionSelectForm**: borderless, TopMost, covers `SystemInformation.VirtualScreen`, draws the frozen screenshot, drag rectangle with outline + size text, Enter/mouse-up confirms, Esc cancels. Returns rect in physical screen coordinates (process is PerMonitorV2 → form pixels = physical pixels; add `SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)` fallback check at startup).
- **OverlayForm**: `FormBorderStyle.None`, `ShowInTaskbar=false`, `TopMost`, `ShowWithoutActivation => true`, `CreateParams.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST`, Opacity 0.85. ~220×34 px positioned just above the slot rect (clamped to screen). Colors: green OPEN, yellow WAITING/SETTLING, red with thick border + "MATCH – press F7" when LOCKED, orange UNKNOWN/Fault with reason, hidden when disarmed. Update only when state text changes (no flicker).
- Program.cs: single-instance mutex, `ApplicationConfiguration.Initialize()`, global exception handler that disarms (pass-through) is NOT acceptable — instead on unhandled exception in engine thread set gate to Fault and keep swallowing until user disarms; log the exception.

## Tests (xUnit, net8.0, Core only) — synthetic data, fake timestamps
- Gate: flash-then-dim → Open (and FlashEnded raised with right duration); flash-then-stay-lit ≥ hold → Locked; no flash but tooltip changed → Settling → Open only after TooltipSettleMs and ConfirmFrames DIM; nothing changes → Fault(Timeout) and still swallowing; very fast repeated clicks (2nd/3rd TryPassClick false during Waiting/Settling; ClickSequence 1); stale frame → TryPassClick false; Unknown while Open → Fault → recovers on DIM; Unknown during Waiting → Fault, not reopened by DIM alone, unlocked only via Unlock; arm while steadily LIT → Locked; arm while DIM → Open; Locked ignores DIM frames until Unlock; Disarmed passes clicks; frames timestamped before click ignored in Waiting; unexpected LIT while Open → blocks.
- SlotClassifier: lit-like frame → Lit with high confidence; dim-like → Dim; noisy lit (±5 random noise, seeded) → Lit; unrelated colour → Unknown (tolerance); midpoint blend → Unknown (confidence); size mismatch → Unknown.
- ChangeDetector: identical → score 0; small noise below delta → 0; text-like block changed → score > threshold, StableChanged after ConfirmFrames only; transient single changed frame → not stable; null baseline → never changed.
- FlashMeasurer suggestion math; HotkeySpec parsing; ConfigStore round-trip + import bare array.

## README.md
Build/publish, first run, calibration walkthrough (choose profile, select slot region tightly inside the item cell, tooltip region over the mod lines; hover the item during countdowns; sample LIT with regex matching, sample DIM with regex not matching (e.g. type `zzzz`), check separation, Measure flash with ~5 non-matching clicks, apply suggestion), crafting flow, poe.re usage (copy button, Ctrl+V into stash search), hotkeys, state colours, troubleshooting (windowed/borderless only — exclusive fullscreen BitBlt returns black → UNKNOWN; UI scale/resolution/stash tab change → recalibrate; tab must be active; search box must keep the regex; HDR/colour filters; software cursor covering slot; PoE window class setting), **Safety decisions** list (every place we chose block over allow: Fault on timeout needs Unlock, stale capture swallows, tooltip-only path waits TooltipSettleMs, unknown blocks, unlock re-arms → re-locks if still lit, UP mirrors DOWN, measure mode raises hold, engine crash → fault), and the "never sends input" guarantee. Log file description.

## Done criteria
`dotnet build AltGuard.sln -c Release` with 0 warnings/errors, `dotnet test` all green, `dotnet publish` single-file succeeds, grep shows no SendInput/mouse_event/keybd_event/ReadProcessMemory/PostMessage to foreign windows, app launches (start the exe for ~3 s then kill it to smoke-test startup).
