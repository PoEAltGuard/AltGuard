using AltGuard.Core.Gate;
using AltGuard.Core.Imaging;

namespace AltGuard.Engine;

/// <summary>Classification stability over the last 3 seconds of frames.</summary>
internal readonly record struct StabilityStats(int Frames, int Unknown, double MinConfidence, double MaxDist);

/// <summary>Immutable view of the engine published for the UI. Preview buffers are shared, read-only for the UI.</summary>
internal sealed record EngineSnapshot(
    GateState State,
    FaultReason Fault,
    string StatusText,
    SlotReading Reading,
    double ChangeScore,
    bool TooltipChanged,
    double[] FlashSamples,
    double? SuggestedHoldMs,
    long Passed,
    long Swallowed,
    long StaleSwallows,
    double CaptureMs,
    bool CaptureOk,
    bool Measuring,
    bool Sampling,
    PixelBuffer? SlotPreview,
    PixelBuffer? TooltipPreview,
    string? EngineError,
    StabilityStats Stability,
    bool Idle = false)
{
    public static readonly EngineSnapshot Empty = new(
        GateState.Disarmed, FaultReason.None, "DISARMED",
        new SlotReading(SlotClass.Unknown, 0, double.NaN, double.NaN),
        0, false, Array.Empty<double>(), null, 0, 0, 0, 0, false, false, false, null, null, null, new StabilityStats(0, 0, 0, 0));
}
