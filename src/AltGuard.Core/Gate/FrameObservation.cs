using AltGuard.Core.Imaging;

namespace AltGuard.Core.Gate;

/// <summary>
/// One captured frame as seen by the gate. <paramref name="TooltipChanged"/> is the confirmed change versus the
/// pre-click baseline; <paramref name="TooltipStable"/> says the tooltip did not change versus the previous frame;
/// <paramref name="HasTooltip"/> is true when a tooltip region is configured (then the tooltip settle rule applies);
/// <paramref name="TooltipChangeStartMs"/> is the time of the first frame of the current changed-versus-baseline run
/// (NaN when unknown).
/// </summary>
public readonly record struct FrameObservation(
    double TimeMs,
    SlotClass Slot,
    double Confidence,
    bool TooltipChanged,
    double ChangeScore,
    bool TooltipStable = true,
    bool HasTooltip = false,
    double TooltipChangeStartMs = double.NaN);
