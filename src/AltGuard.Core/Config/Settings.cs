using System.ComponentModel;
using System.Text.Json.Serialization;

namespace AltGuard.Core.Config;

public sealed class Settings
{
    [Category("Hotkeys"), Description("Toggle arm/disarm. Format: Ctrl+Shift+F7, F6, etc.")]
    public string HotkeyArm { get; set; } = "F6";
    [Category("Hotkeys"), Description("Unlock after a match (releases the lock at once) or a fault (re-arms).")]
    public string HotkeyUnlock { get; set; } = "F7";
    [Category("Hotkeys"), Description("Start the guided setup, then advance each step.")]
    public string HotkeyCalibrate { get; set; } = "F8";
    [Category("Hotkeys"), Description("Toggle the status overlay.")]
    public string HotkeyOverlay { get; set; } = "F9";
    [Category("Hotkeys"), Description("Open or close the preset list next to the cursor. While AltGuard runs, AltGuard owns this key combination and the game does not receive it.")]
    public string HotkeyPresets { get; set; } = "Shift+R";

    [Category("Timing"), Description("Max time after a passed click to see the server update before the gate faults (ms).")]
    public double TimeoutMs { get; set; } = 1500;
    [Category("Timing"), Description("LIT must be held at least this long to count as a match (ms). Must be longer than the update flash.")]
    public double MatchHoldMs { get; set; } = 250;
    [Category("Timing"), Description("How long a match blocks clicks before they pass again (ms). 0 = stay locked until the unlock hotkey. After the pause the guard re-arms once the slot reads non-match.")]
    public double MatchLockMs { get; set; } = 1200;
    [Category("Timing"), Description("Minimum time from the first tooltip change after a click until the gate may reopen (ms). The learned highlight lag + 60 ms can raise it (see Advanced calibration).")]
    public double TooltipSettleMs { get; set; } = 40;
    [Category("Timing"), Description("The tooltip must be unchanged for this many consecutive frames before the gate may reopen after a click.")]
    public int TooltipStableFrames { get; set; } = 2;
    [Category("Timing"), Description("Consecutive frames needed to confirm DIM / stable tooltip change.")]
    public int ConfirmFrames { get; set; } = 2;
    [Category("Timing"), Description("Capture polling interval while armed (ms).")]
    public double PollIntervalMs { get; set; } = 5;
    [Category("Timing"), Description("If the newest capture is older than this, clicks are swallowed (ms).")]
    public double StaleFrameMs { get; set; } = 250;
    [Category("Timing"), Description("While the window anchor is missing and the slot reads Unknown for this long, AltGuard pauses (ms).")]
    public double PauseDelayMs { get; set; } = 500;
    [Category("Timing"), Description("While paused, a click near the item is held until the cursor has rested there this long and the slot still reads Unknown (ms). The game needs a few frames to draw the hover highlight.")]
    public double PauseHoverSettleMs { get; set; } = 100;

    [Category("Detection"), Description("Max mean RGB difference to a sample for the slot to be classified (0-255).")]
    public double SlotTolerance { get; set; } = 30;
    [Category("Detection"), Description("Minimum classification confidence (0-1) or the slot is UNKNOWN.")]
    public double MinConfidence { get; set; } = 0.25;
    [Category("Detection"), Description("Per-channel LIT/DIM difference (0-255) for a pixel to count as part of the highlight when building the slot mask.")]
    public double MaskDelta { get; set; } = 60;
    [Category("Detection"), Description("Fraction (0-1) of a row or column that must differ for its pixels to count as highlight border lines.")]
    public double LineFraction { get; set; } = 0.7;
    [Category("Detection"), Description("Extra margin (0-255) around the min/max range seen while sampling before a pixel counts as differing from a sample.")]
    public double EnvelopeMargin { get; set; } = 4;
    [Category("Detection"), Description("Percent of tooltip pixels that must change to count as a tooltip update.")]
    public double ChangeThresholdPercent { get; set; } = 0.05;
    [Category("Detection"), Description("Per-pixel luma difference counted as changed (0-255).")]
    public int ChangePixelDelta { get; set; } = 24;

    [Category("Sound"), Description("Play a sound once each time the gate locks on a match.")]
    public bool MatchSoundEnabled { get; set; } = true;
    [Category("Sound"), Description("Sound file (.wav, .mp3, .ogg if Windows can play it). Empty = built-in chime.")]
    public string MatchSoundFile { get; set; } = "";
    [Category("Sound"), Description("Volume of the match sound (0-100).")]
    public int MatchSoundVolume { get; set; } = 60;
    [Category("Behavior"), Description("Mouse button that unlocks like the unlock hotkey. It is swallowed only while MATCH or BLOCKED shows and the cursor is over the guarded slot; everywhere else it works normally."),
     JsonConverter(typeof(JsonStringEnumConverter))]
    public UnlockMouseButton UnlockMouseButton { get; set; } = UnlockMouseButton.Right;
    [Category("Behavior"), Description("Only guard while Path of Exile is the active (foreground) window. Detected from the window class/title only; the game process is never opened.")]
    public bool GuardOnlyWhenGameActive { get; set; } = true;
    [Category("Behavior"), Description("Pause the guard (clicks pass away from the item) while the stash or inventory window is closed, and resume when it opens again. Needs a window anchor (Calibration tab). Without an anchor nothing changes.")]
    public bool PauseWhenWindowClosed { get; set; } = true;
    [Category("Behavior"), Description("Show the small always-on-top status overlay.")]
    public bool ShowOverlay { get; set; } = true;
    [Category("Behavior"), Description("Where the overlay badge sits relative to the slot. It never covers the slot or the tooltip band; if the chosen spot does not fit it tries the others."),
     JsonConverter(typeof(JsonStringEnumConverter))]
    public OverlayPosition OverlayPosition { get; set; } = OverlayPosition.BelowSlot;
    [Category("Behavior"), Description("Only swallow clicks that land on the Path of Exile window. Otherwise every click outside this app is gated.")]
    public bool GateOnlyOnPoeWindow { get; set; } = true;
    [Category("Behavior"), Description("Window class name of the Path of Exile window.")]
    public string PoeWindowClass { get; set; } = "POEWindowClass";
    [Category("Behavior"), Description("Countdown before sampling or region selection so you can hover the item (seconds).")]
    public int SampleDelaySeconds { get; set; } = 3;
    [Category("Calibration"), Description("How long Sample LIT / Sample DIM record frames (ms). Longer captures more of the border pulse.")]
    public int SampleDurationMs { get; set; } = 1500;
    [Category("Behavior"), Description("Name of the active calibration profile.")]
    public string ActiveProfile { get; set; } = "Default";

    [Category("Window"), Description("The close button hides AltGuard to the tray icon instead of exiting (use Exit in the tray menu).")]
    public bool CloseToTray { get; set; } = true;
    [Category("Window"), Description("Start hidden in the tray.")]
    public bool StartMinimized { get; set; } = false;
    [Category("Window"), Description("Arm on startup when the active profile is set up and matches the current screen.")]
    public bool ArmOnLaunch { get; set; } = false;
    /// <summary>Last window position and size (restored only when it is still on a screen).</summary>
    [Browsable(false)]
    public RectI? WindowBounds { get; set; }
    [Browsable(false)]
    public bool WindowMaximized { get; set; }
    /// <summary>The one-time "still running in the tray" balloon has been shown.</summary>
    [Browsable(false)]
    public bool TrayHintShown { get; set; }

    public Settings Clone() => (Settings)MemberwiseClone();
}
