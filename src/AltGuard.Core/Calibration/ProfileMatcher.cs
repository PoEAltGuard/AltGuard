using AltGuard.Core.Config;

namespace AltGuard.Core.Calibration;

/// <summary>Screen geometry that a calibration depends on: virtual-screen size in pixels and the system DPI.</summary>
public readonly record struct ScreenInfo(int Width, int Height, int Dpi)
{
    public string Resolution => Width + "x" + Height;
}

public enum ProfileCheckKind
{
    /// <summary>The active profile was set up for the current screen.</summary>
    Ok,
    /// <summary>The active profile has no recorded screen (older config); it is assumed valid and should be stamped.</summary>
    Unrecorded,
    /// <summary>The active profile does not match but another calibrated profile does: <see cref="ProfileCheck.SwitchTo"/>.</summary>
    Switch,
    /// <summary>No profile matches the current screen; the user must re-run setup.</summary>
    Mismatch,
}

public readonly record struct ProfileCheck(ProfileCheckKind Kind, string? SwitchTo, ScreenInfo? Recorded);

/// <summary>Pure logic that compares the screen recorded in a profile with the current one and picks a matching profile.</summary>
public static class ProfileMatcher
{
    public static bool HasRecorded(CalibrationProfile p) => p.ScreenWidth > 0 && p.ScreenHeight > 0 && p.Dpi > 0;

    public static ScreenInfo RecordedOf(CalibrationProfile p) => new(p.ScreenWidth, p.ScreenHeight, p.Dpi);

    /// <summary>True when the recorded screen equals the current one exactly (resolution and DPI).</summary>
    public static bool Matches(CalibrationProfile p, ScreenInfo current) => HasRecorded(p) && RecordedOf(p) == current;

    public static void Stamp(CalibrationProfile p, ScreenInfo current)
    {
        p.ScreenWidth = current.Width;
        p.ScreenHeight = current.Height;
        p.Dpi = current.Dpi;
    }

    /// <summary>
    /// Checks the active profile against the current screen. When it differs, the first other calibrated profile with a recorded
    /// screen equal to the current one is picked (list order). Unknown active names count as Ok (the caller repairs the name).
    /// </summary>
    public static ProfileCheck Check(IReadOnlyList<CalibrationProfile> profiles, string activeName, ScreenInfo current)
    {
        CalibrationProfile? active = null;
        foreach (var p in profiles) if (p.Name == activeName) { active = p; break; }
        if (active == null) return new ProfileCheck(ProfileCheckKind.Ok, null, null);
        if (!HasRecorded(active)) return new ProfileCheck(ProfileCheckKind.Unrecorded, null, null);
        if (RecordedOf(active) == current) return new ProfileCheck(ProfileCheckKind.Ok, null, null);
        foreach (var p in profiles)
            if (!ReferenceEquals(p, active) && p.IsCalibrated() && Matches(p, current))
                return new ProfileCheck(ProfileCheckKind.Switch, p.Name, RecordedOf(active));
        return new ProfileCheck(ProfileCheckKind.Mismatch, null, RecordedOf(active));
    }

    /// <summary>"1920x1080 → 2560x1440"; when only the DPI differs the scale is appended ("1920x1080 @100% → 1920x1080 @125%").</summary>
    public static string ChangeText(ScreenInfo old, ScreenInfo now)
    {
        if (old.Width == now.Width && old.Height == now.Height)
            return old.Resolution + " @" + Percent(old.Dpi) + " → " + now.Resolution + " @" + Percent(now.Dpi);
        return old.Resolution + " → " + now.Resolution;
    }

    private static string Percent(int dpi) => (int)Math.Round(dpi * 100.0 / 96.0) + "%";
}
