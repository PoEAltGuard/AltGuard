using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using AltGuard.Core.Gate;
using AltGuard.Native;

namespace AltGuard.UI;

internal enum TrayState { Disarmed, Open, Wait, Match, Blocked, Idle, Paused }

/// <summary>
/// Notification-area icon: a small diamond coloured by the gate state, a themed context menu and a one-time balloon.
/// The icon is only redrawn when the state changes; the previous icon handle is destroyed.
/// </summary>
internal sealed class TrayController : IDisposable
{
    private readonly NotifyIcon _icon = new();
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _armItem = new("Arm");
    private readonly Func<bool> _isArmed;
    private Icon? _current;
    private IntPtr _currentHandle;
    private TrayState? _shown;

    public TrayController(Action show, Action toggleArm, Action presets, Action exit, Func<bool> isArmed)
    {
        _isArmed = isArmed;
        _menu.Renderer = new ToolStripProfessionalRenderer(new DarkColors());
        _menu.BackColor = Theme.PanelBg;
        _menu.ForeColor = Theme.Text;
        _menu.Font = Theme.Body;
        _menu.ShowImageMargin = false;
        var showItem = new ToolStripMenuItem("Show");
        var presetsItem = new ToolStripMenuItem("Presets…");
        var exitItem = new ToolStripMenuItem("Exit");
        foreach (var it in new[] { showItem, _armItem, presetsItem, exitItem })
        {
            it.ForeColor = Theme.Text;
            it.BackColor = Theme.PanelBg;
        }
        showItem.Font = new Font(Theme.Body, FontStyle.Bold);
        showItem.Click += (_, _) => show();
        _armItem.Click += (_, _) => toggleArm();
        presetsItem.Click += (_, _) => presets();
        exitItem.Click += (_, _) => exit();
        _menu.Items.AddRange(new ToolStripItem[] { showItem, _armItem, presetsItem, new ToolStripSeparator(), exitItem });
        _menu.Opening += (_, _) => _armItem.Text = _isArmed() ? "Disarm" : "Arm";
        _icon.ContextMenuStrip = _menu;
        _icon.DoubleClick += (_, _) => show();
        SetState(TrayState.Disarmed);
        _icon.Visible = true;
    }

    /// <summary>Maps the engine state to the tray state.</summary>
    public static TrayState Map(GateState state, bool idle, FaultReason fault) => state switch
    {
        GateState.Disarmed => TrayState.Disarmed,
        GateState.Open => TrayState.Open,
        GateState.Arming => idle ? TrayState.Idle : TrayState.Wait,
        GateState.Waiting or GateState.ClickPending or GateState.Settling => TrayState.Wait,
        GateState.Locked or GateState.Released => TrayState.Match,
        GateState.Fault when fault == FaultReason.Unreadable => TrayState.Idle,
        GateState.Paused => TrayState.Paused,
        _ => TrayState.Blocked,
    };

    private static string Label(TrayState s) => s switch
    {
        TrayState.Disarmed => "disarmed",
        TrayState.Open => "open",
        TrayState.Wait => "waiting",
        TrayState.Match => "match",
        TrayState.Blocked => "blocked",
        TrayState.Paused => "PAUSED - window closed",
        _ => "idle",
    };

    /// <summary>Updates icon and tooltip when the state changed since the last call.</summary>
    public void Update(GateState state, bool idle, FaultReason fault) => SetState(Map(state, idle, fault));

    private void SetState(TrayState s)
    {
        if (_shown == s) return;
        _shown = s;
        IntPtr handle = IntPtr.Zero;
        Icon? icon = null;
        try
        {
            using var bmp = Draw(s);
            handle = bmp.GetHicon();
            icon = Icon.FromHandle(handle);
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or OutOfMemoryException)
        {
            if (handle != IntPtr.Zero) NativeMethods.DestroyIcon(handle);
            handle = IntPtr.Zero;
            icon = null;
        }
        if (icon != null)
        {
            var old = _current;
            var oldHandle = _currentHandle;
            _icon.Icon = icon;
            _current = icon;
            _currentHandle = handle;
            old?.Dispose();
            if (oldHandle != IntPtr.Zero) NativeMethods.DestroyIcon(oldHandle);
        }
        _icon.Text = "AltGuard – " + Label(s);
    }

    private static Color ColorOf(TrayState s) => s switch
    {
        TrayState.Disarmed => Color.FromArgb(0x7A, 0x7A, 0x7A),
        TrayState.Open => Theme.StateOpen,
        TrayState.Wait => Theme.StateWait,
        TrayState.Match => Theme.GoldBright,
        TrayState.Blocked => Theme.StateBlocked,
        _ => Theme.Muted,
    };

    private static Bitmap Draw(TrayState s)
    {
        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        float c = size / 2f, r = size / 2f - 1f;
        using var dia = Theme.Diamond(c, c, r);
        Color col = ColorOf(s);
        if (s == TrayState.Idle || s == TrayState.Paused)
        {
            using var pen = new Pen(col, Math.Max(2f, size / 8f));
            g.DrawPath(pen, dia);
        }
        else
        {
            using var fill = new SolidBrush(col);
            g.FillPath(fill, dia);
            using var edge = new Pen(Color.FromArgb(0x1A, 0x14, 0x0C), Math.Max(1f, size / 16f));
            g.DrawPath(edge, dia);
        }
        return bmp;
    }

    public void ShowBalloon(string title, string text)
    {
        try { _icon.ShowBalloonTip(5000, title, text, ToolTipIcon.Info); }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { /* tray unavailable */ }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _current?.Dispose();
        _current = null;
        if (_currentHandle != IntPtr.Zero) NativeMethods.DestroyIcon(_currentHandle);
        _currentHandle = IntPtr.Zero;
    }

    private sealed class DarkColors : ProfessionalColorTable
    {
        public DarkColors() { UseSystemColors = false; }
        public override Color ToolStripDropDownBackground => Theme.PanelBg;
        public override Color ImageMarginGradientBegin => Theme.PanelBg;
        public override Color ImageMarginGradientMiddle => Theme.PanelBg;
        public override Color ImageMarginGradientEnd => Theme.PanelBg;
        public override Color MenuBorder => Theme.Gold;
        public override Color MenuItemBorder => Theme.Gold;
        public override Color MenuItemSelected => Theme.Mix(Theme.RaisedBg, Theme.Gold, 0.28);
        public override Color MenuItemSelectedGradientBegin => Theme.Mix(Theme.RaisedBg, Theme.Gold, 0.28);
        public override Color MenuItemSelectedGradientEnd => Theme.Mix(Theme.RaisedBg, Theme.Gold, 0.28);
        public override Color SeparatorDark => Theme.Border;
        public override Color SeparatorLight => Theme.Border;
    }
}
