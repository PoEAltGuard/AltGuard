using System.Globalization;

namespace AltGuard.Core.Gate;

/// <summary>
/// Per-click timing, all relative to the click time in ms (NaN = never happened): first tooltip change, tooltip
/// stable for the required frames, first LIT frame, and reopening of the gate.
/// </summary>
public readonly record struct ClickTiming(double TipMs, double StableMs, double LitMs, double OpenMs, string Outcome)
{
    private static string F(string name, double v)
        => double.IsNaN(v) ? name + "-" : name + "+" + Math.Round(v).ToString("F0", CultureInfo.InvariantCulture) + "ms";

    /// <summary>"timing: tip+140ms stable+190ms lit- open+205ms" (a trailing outcome in brackets unless the gate opened).</summary>
    public string Format()
        => "timing: " + F("tip", TipMs) + " " + F("stable", StableMs) + " " + F("lit", LitMs) + " " + F("open", OpenMs)
           + (Outcome == "open" ? "" : " [" + Outcome + "]");
}
