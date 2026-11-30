using System.ComponentModel;
using AltGuard.Core.Config;

namespace AltGuard.UI;

/// <summary>The everyday subset of <see cref="Settings"/>, edited in place through a PropertyGrid.</summary>
internal sealed class BasicSettingsView
{
    private readonly Settings _s;

    public BasicSettingsView(Settings s) => _s = s;

    [Category("Hotkeys"), DisplayName("Arm / disarm"), Description("Toggle arm/disarm. Format: Ctrl+Shift+F7, F6, etc.")]
    public string HotkeyArm { get => _s.HotkeyArm; set => _s.HotkeyArm = value; }

    [Category("Hotkeys"), DisplayName("Unlock / cancel setup"), Description("Unlock after a match or fault; also cancels the guided setup.")]
    public string HotkeyUnlock { get => _s.HotkeyUnlock; set => _s.HotkeyUnlock = value; }

    [Category("Hotkeys"), DisplayName("Setup (advance step)"), Description("Start the guided setup, then advance each step.")]
    public string HotkeyCalibrate { get => _s.HotkeyCalibrate; set => _s.HotkeyCalibrate = value; }

    [Category("Hotkeys"), DisplayName("Toggle overlay"), Description("Toggle the status overlay.")]
    public string HotkeyOverlay { get => _s.HotkeyOverlay; set => _s.HotkeyOverlay = value; }

    [Category("Hotkeys"), DisplayName("Preset list"), Description("Open or close the preset list next to the cursor. While AltGuard runs it owns this key combination; the game does not receive it.")]
    public string HotkeyPresets { get => _s.HotkeyPresets; set => _s.HotkeyPresets = value; }

    [Category("Behavior"), DisplayName("Show overlay"), Description("Show the small always-on-top status overlay.")]
    public bool ShowOverlay { get => _s.ShowOverlay; set => _s.ShowOverlay = value; }

    [Category("Behavior"), DisplayName("Overlay position"), Description("Where the status badge sits relative to the slot. It never covers the slot or the tooltip band; if the chosen spot does not fit it tries the other anchors.")]
    public OverlayPosition OverlayPosition { get => _s.OverlayPosition; set => _s.OverlayPosition = value; }

    [Category("Behavior"), DisplayName("Pause when window closed"), Description("Pause the guard (clicks pass away from the item) while the stash or inventory window is closed, and resume when it opens again. Needs a window anchor (Calibration tab).")]
    public bool PauseWhenWindowClosed { get => _s.PauseWhenWindowClosed; set => _s.PauseWhenWindowClosed = value; }

    [Category("Timing"), DisplayName("Match hold time (ms)"), Description("The item must stay highlighted this long to count as a match. Must be longer than the update flash.")]
    public double MatchHoldMs { get => _s.MatchHoldMs; set => _s.MatchHoldMs = value; }

    [Category("Timing"), DisplayName("Timeout (ms)"), Description("Max time after a click to see the server update before the gate stops clicks.")]
    public double TimeoutMs { get => _s.TimeoutMs; set => _s.TimeoutMs = value; }
}
