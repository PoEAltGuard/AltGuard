using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Native;

namespace AltGuard.Input;

/// <summary>
/// Low-level mouse hook on a dedicated thread. It only ever swallows physical clicks (returns 1): left clicks per the gate, and the configured unlock button
/// (swallowed only while MATCH or BLOCKED shows and the cursor is over the guarded slot). It never injects or sends anything;
/// the unlock request is a PostMessage to OUR OWN main window. The callback does no allocation, logging or locking.
/// </summary>
internal sealed unsafe class MouseHook
{
    private readonly ClickGate _gate;
    private readonly AutoResetEvent _clickEvent;
    private readonly NativeMethods.LowLevelMouseProc _proc;
    private readonly uint _ownPid = NativeMethods.GetCurrentProcessId();
    private readonly char[] _classBuf = new char[64];

    private Thread? _thread;
    private IntPtr _hook;
    private volatile uint _threadId;
    private readonly ManualResetEventSlim _ready = new(false);
    private volatile bool _installed;

    // Settings (written by the UI thread, read by the hook thread).
    private volatile bool _gateOnlyOnPoe = true;
    private volatile char[] _poeClass = "POEWindowClass".ToCharArray();
    private volatile bool _guardOnlyWhenGameActive = true;
    private volatile int _unlockButton = (int)UnlockMouseButton.Right;
    private volatile SlotBounds? _slot;
    private IntPtr _unlockTarget; // own main window; written once from the UI thread

    private sealed record SlotBounds(int X, int Y, int W, int H);

    // Paused (window closed) click rules; hook-thread state except SetSlot.
    private readonly PausedClickPolicy _paused = new();

    // Hook-thread-only state.
    private bool _lastDownSwallowed;
    private int _pendingUpMsg;   // unlock-button UP message that must still be swallowed (0 = none)
    private uint _pendingUpX;    // XBUTTON number of that UP (1 or 2), 0 otherwise
    private IntPtr _cachedRoot;
    private bool _cachedIsPoe;
    private bool _cachedIsOwn;
    private uint _cachedTick;

    public MouseHook(ClickGate gate, AutoResetEvent clickEvent)
    {
        _gate = gate;
        _clickEvent = clickEvent;
        _proc = HookProc; // keep delegate alive
    }

    public bool Installed => _installed;

    /// <summary>Foreground-window tracker (class/title only). Started and refreshed by the UI thread.</summary>
    public ForegroundWatcher Foreground { get; } = new();

    public void Configure(bool gateOnlyOnPoe, string poeClass, bool guardOnlyWhenGameActive, UnlockMouseButton unlockButton)
    {
        _poeClass = (poeClass ?? "").ToCharArray();
        _gateOnlyOnPoe = gateOnlyOnPoe;
        _guardOnlyWhenGameActive = guardOnlyWhenGameActive;
        _unlockButton = (int)unlockButton;
        Foreground.SetPoeClass(poeClass ?? "");
        _cachedRoot = IntPtr.Zero;
    }

    /// <summary>The guarded slot in screen pixels (null = unknown; the unlock button then never gets swallowed).</summary>
    public void SetSlot(RectI? slot)
    {
        _slot = slot is { IsValid: true } r ? new SlotBounds(r.X, r.Y, r.W, r.H) : null;
        _paused.SetSlot(slot);
    }

    /// <summary>Our own main window; it receives WM_APP_UNLOCK when the unlock button is pressed over the slot.</summary>
    public void SetUnlockTarget(IntPtr hwnd) => _unlockTarget = hwnd;

    public bool Start()
    {
        if (_thread != null) return _installed;
        _thread = new Thread(Run) { Name = "AltGuard.MouseHook", IsBackground = true, Priority = ThreadPriority.Highest };
        _thread.Start();
        _ready.Wait(5000);
        return _installed;
    }

    public void Stop()
    {
        var t = _thread;
        if (t == null) return;
        uint id = _threadId;
        if (id != 0) NativeMethods.PostThreadMessage(id, NativeMethods.WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
        t.Join(2000);
        _thread = null;
        _installed = false;
    }

    private void Run()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        _hook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _proc, NativeMethods.GetModuleHandle(null), 0);
        _installed = _hook != IntPtr.Zero;
        _ready.Set();
        if (!_installed) return;
        while (NativeMethods.GetMessage(out _, IntPtr.Zero, 0, 0) > 0)
        {
            // Messages are not dispatched; the hook is invoked by the system while we wait.
        }
        NativeMethods.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0) return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
        int msg = (int)wParam;
        if (msg == NativeMethods.WM_MOUSEMOVE)
        {
            // Cheap path: only while Paused, a rect check and a timestamp. Everything else returns at once.
            if (_gate.State == GateState.Paused)
            {
                var mi = (NativeMethods.MSLLHOOKSTRUCT*)lParam;
                _paused.OnMove(mi->pt.X, mi->pt.Y, Clock.NowMs());
            }
            else
            {
                _paused.Reset();
            }
            return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
        }
        if (msg == NativeMethods.WM_LBUTTONDOWN)
        {
            var info = (NativeMethods.MSLLHOOKSTRUCT*)lParam;
            double now = Clock.NowMs();
            var gs = _gate.State;
            // A click that lands on the game window is always gated, even when the game is not yet foreground (that click would
            // activate it and reach the slot). The "game active" setting only lets clicks on OTHER windows pass.
            if (gs == GateState.Disarmed || gs == GateState.Released
                || !IsTarget(info->pt)
                || (_guardOnlyWhenGameActive && !Foreground.GameActive && !_cachedIsPoe))
            {
                _lastDownSwallowed = false;
                return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
            }
            // A click away from the item cannot touch it: it passes in every armed state without changing the gate
            // (menus, trade, other stash items, the world). Unknown slot = everything counts as near the item.
            if (!_paused.InZone(info->pt.X, info->pt.Y))
            {
                _lastDownSwallowed = false;
                return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
            }
            if (_gate.State == GateState.Paused)
            {
                // Window closed: clicks away from the item pass, clicks near it pass only after a frame confirmed the slot
                // still reads Unknown once the cursor had rested there. Does not touch the gate state.
                if (_paused.ShouldPass(info->pt.X, info->pt.Y, now, _gate.PausedConfirmSlotCaptureMs, _gate.Options.PauseHoverSettleMs))
                {
                    _lastDownSwallowed = false;
                    _gate.CountPausedPass();
                    return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
                }
                _gate.CountSwallowed();
                _lastDownSwallowed = true;
                return (IntPtr)1;
            }
            _paused.Reset();
            if (_gate.TryPassClick(now))
            {
                _lastDownSwallowed = false;
                _clickEvent.Set();
                return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
            }
            _lastDownSwallowed = true;
            return (IntPtr)1;
        }
        if (msg == NativeMethods.WM_LBUTTONUP)
        {
            if (_lastDownSwallowed)
            {
                _lastDownSwallowed = false;
                return (IntPtr)1;
            }
            return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
        }
        if (msg >= NativeMethods.WM_RBUTTONDOWN && msg <= NativeMethods.WM_XBUTTONUP && msg != 0x0209 && msg != 0x020A)
        {
            var info = (NativeMethods.MSLLHOOKSTRUCT*)lParam;
            uint xbtn = (msg == NativeMethods.WM_XBUTTONDOWN || msg == NativeMethods.WM_XBUTTONUP) ? info->mouseData >> 16 : 0;
            // The UP that matches a swallowed unlock DOWN is swallowed even if the gate state changed meanwhile.
            int pending = _pendingUpMsg;
            if (pending != 0 && msg == pending && xbtn == _pendingUpX)
            {
                _pendingUpMsg = 0;
                _pendingUpX = 0;
                return (IntPtr)1;
            }
            if (IsUnlockDown(msg, xbtn))
            {
                var gs = _gate.State;
                if ((gs == GateState.Locked || gs == GateState.Fault)
                    && (!_guardOnlyWhenGameActive || Foreground.GameActive)
                    && OnSlot(info->pt) && IsTarget(info->pt)
                    && _unlockTarget != IntPtr.Zero
                    && NativeMethods.PostMessage(_unlockTarget, NativeMethods.WM_APP_UNLOCK, UIntPtr.Zero, IntPtr.Zero))
                {
                    _pendingUpMsg = UpOf(msg);
                    _pendingUpX = xbtn;
                    return (IntPtr)1;
                }
            }
        }
        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static int UpOf(int downMsg) => downMsg switch
    {
        NativeMethods.WM_RBUTTONDOWN => NativeMethods.WM_RBUTTONUP,
        NativeMethods.WM_MBUTTONDOWN => NativeMethods.WM_MBUTTONUP,
        _ => NativeMethods.WM_XBUTTONUP,
    };

    /// <summary>True when <paramref name="msg"/> is the DOWN event of the configured unlock button.</summary>
    private bool IsUnlockDown(int msg, uint xbtn)
    {
        switch ((UnlockMouseButton)_unlockButton)
        {
            case UnlockMouseButton.Right: return msg == NativeMethods.WM_RBUTTONDOWN;
            case UnlockMouseButton.Middle: return msg == NativeMethods.WM_MBUTTONDOWN;
            case UnlockMouseButton.XButton1: return msg == NativeMethods.WM_XBUTTONDOWN && xbtn == 1;
            case UnlockMouseButton.XButton2: return msg == NativeMethods.WM_XBUTTONDOWN && xbtn == 2;
            default: return false;
        }
    }

    /// <summary>True when the point lies inside the guarded slot rectangle (false when no slot is known).</summary>
    private bool OnSlot(NativeMethods.POINT pt)
    {
        var s = _slot;
        return s != null && pt.X >= s.X && pt.X < s.X + s.W && pt.Y >= s.Y && pt.Y < s.Y + s.H;
    }

    /// <summary>True when a click at this point should be gated. Fails closed (unknown window = gated).</summary>
    private bool IsTarget(NativeMethods.POINT pt)
    {
        IntPtr hwnd = NativeMethods.WindowFromPoint(pt);
        IntPtr root = hwnd == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
        if (root == IntPtr.Zero) { _cachedRoot = IntPtr.Zero; _cachedIsPoe = true; return true; }
        uint tick = (uint)Environment.TickCount;
        if (root != _cachedRoot || tick - _cachedTick > 2000)
        {
            _cachedRoot = root;
            _cachedTick = tick;
            _cachedIsPoe = false;
            _cachedIsOwn = false;
            NativeMethods.GetWindowThreadProcessId(root, out uint pid);
            _cachedIsOwn = pid == _ownPid;
            char[] want = _poeClass;
            fixed (char* buf = _classBuf)
            {
                int n = NativeMethods.GetClassName(root, buf, _classBuf.Length);
                if (n <= 0)
                {
                    _cachedRoot = IntPtr.Zero; // unreadable: treat as target (and as the game), retry next time
                    _cachedIsPoe = true;
                    return true;
                }
                _cachedIsPoe = n == want.Length;
                for (int i = 0; _cachedIsPoe && i < n; i++)
                    if (buf[i] != want[i]) _cachedIsPoe = false;
            }
        }
        if (_gateOnlyOnPoe) return _cachedIsPoe;
        return !_cachedIsOwn;
    }
}
