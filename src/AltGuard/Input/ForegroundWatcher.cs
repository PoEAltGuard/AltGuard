using AltGuard.Native;

namespace AltGuard.Input;

/// <summary>
/// Tracks whether Path of Exile is the foreground window. It only looks at the foreground window's class name, caption and owning
/// process id (GetClassName / GetWindowText / GetWindowThreadProcessId); the game process is never opened. The result is a volatile
/// bool that the mouse hook reads. Our own windows (main window, overlay, dialogs) always count as "not the game", so clicks in
/// them pass. When the foreground window cannot be determined the result is "game active" (block = safe).
/// Must be started and refreshed on the UI thread (the WinEvent callback is delivered there).
/// </summary>
internal sealed unsafe class ForegroundWatcher : IDisposable
{
    private const string GameClass = "POEWindowClass";
    private const string GameTitlePrefix = "Path of Exile";

    private readonly NativeMethods.WinEventDelegate _proc; // GC-rooted for the lifetime of the hook
    private readonly uint _ownPid = NativeMethods.GetCurrentProcessId();
    private readonly char[] _buf = new char[256];
    private volatile bool _gameActive = true; // fail closed until the first check
    private volatile string _poeClass = GameClass;
    private IntPtr _hook;

    public ForegroundWatcher() => _proc = OnEvent;

    /// <summary>True when the game is the foreground window, or when that could not be determined.</summary>
    public bool GameActive => _gameActive;

    public void SetPoeClass(string poeClass) => _poeClass = string.IsNullOrEmpty(poeClass) ? GameClass : poeClass;

    /// <summary>UI thread: installs the foreground-change notification and performs the first check.</summary>
    public void Start()
    {
        if (_hook == IntPtr.Zero)
        {
            _hook = NativeMethods.SetWinEventHook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _proc, 0, 0, NativeMethods.WINEVENT_OUTOFCONTEXT);
        }
        Refresh();
    }

    private void OnEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time) => Refresh();

    /// <summary>UI thread: re-reads the foreground window (also called when arming and periodically as a backstop).</summary>
    public void Refresh()
    {
        try { _gameActive = Evaluate(NativeMethods.GetForegroundWindow()); }
        catch (Exception) { _gameActive = true; }
    }

    private bool Evaluate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return true;
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == _ownPid) return false;
        fixed (char* p = _buf)
        {
            int n = NativeMethods.GetClassName(hwnd, p, _buf.Length);
            if (n <= 0) return true;
            if (Equals(p, n, GameClass) || Equals(p, n, _poeClass)) return true;
            int t = NativeMethods.GetWindowText(hwnd, p, _buf.Length);
            return t >= GameTitlePrefix.Length && Equals(p, GameTitlePrefix.Length, GameTitlePrefix);
        }
    }

    private static bool Equals(char* p, int n, string want)
    {
        if (n != want.Length) return false;
        for (int i = 0; i < n; i++) if (p[i] != want[i]) return false;
        return true;
    }

    public void Dispose()
    {
        var h = _hook;
        _hook = IntPtr.Zero;
        if (h != IntPtr.Zero) NativeMethods.UnhookWinEvent(h);
    }
}
