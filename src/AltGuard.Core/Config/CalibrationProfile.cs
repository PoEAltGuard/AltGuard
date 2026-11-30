using AltGuard.Core.Imaging;

namespace AltGuard.Core.Config;

public readonly record struct RectI(int X, int Y, int W, int H)
{
    public bool IsValid => W > 0 && H > 0;
}

public sealed class SampleData
{
    public int Width { get; set; }
    public int Height { get; set; }
    public string BgraBase64 { get; set; } = "";
    /// <summary>Per-pixel per-channel minimum seen while sampling (optional; absent = mean).</summary>
    public string? MinBase64 { get; set; }
    /// <summary>Per-pixel per-channel maximum seen while sampling (optional; absent = mean).</summary>
    public string? MaxBase64 { get; set; }

    public static SampleData FromBuffer(PixelBuffer b) => new()
    {
        Width = b.Width,
        Height = b.Height,
        BgraBase64 = Convert.ToBase64String(b.Bgra),
    };

    public static SampleData FromEnvelope(PixelBuffer mean, PixelBuffer min, PixelBuffer max) => new()
    {
        Width = mean.Width,
        Height = mean.Height,
        BgraBase64 = Convert.ToBase64String(mean.Bgra),
        MinBase64 = Convert.ToBase64String(min.Bgra),
        MaxBase64 = Convert.ToBase64String(max.Bgra),
    };

    public PixelBuffer? ToBuffer() => Decode(BgraBase64);

    /// <summary>Minimum envelope, or null when absent or invalid.</summary>
    public PixelBuffer? ToMinBuffer() => Decode(MinBase64);

    /// <summary>Maximum envelope, or null when absent or invalid.</summary>
    public PixelBuffer? ToMaxBuffer() => Decode(MaxBase64);

    public SampleData Clone() => new()
    {
        Width = Width, Height = Height, BgraBase64 = BgraBase64, MinBase64 = MinBase64, MaxBase64 = MaxBase64,
    };

    private PixelBuffer? Decode(string? base64)
    {
        try
        {
            if (string.IsNullOrEmpty(base64) || Width <= 0 || Height <= 0) return null;
            var bytes = Convert.FromBase64String(base64);
            if (bytes.Length != Width * Height * 4) return null;
            return new PixelBuffer(Width, Height, bytes);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

public sealed class CalibrationProfile
{
    public string Name { get; set; } = "Default";
    public RectI? SlotRect { get; set; }
    public RectI? TooltipRect { get; set; }
    public SampleData? LitSample { get; set; }
    public SampleData? DimSample { get; set; }
    /// <summary>Optional window anchor: a small screen rectangle over a fixed part of the stash / inventory window frame (screen pixels).</summary>
    public RectI? AnchorRect { get; set; }
    /// <summary>Envelope (mean/min/max, same format as the slot samples) of the anchor rectangle recorded while the window was open.</summary>
    public SampleData? AnchorSample { get; set; }
    /// <summary>Largest delay seen between the first tooltip change and the first LIT frame of a match (ms). Learned, never lowered automatically.</summary>
    public double ObservedHighlightLagMs { get; set; }
    /// <summary>Virtual-screen width in pixels when the profile was set up (0 = not recorded).</summary>
    public int ScreenWidth { get; set; }
    /// <summary>Virtual-screen height in pixels when the profile was set up (0 = not recorded).</summary>
    public int ScreenHeight { get; set; }
    /// <summary>System DPI when the profile was set up (0 = not recorded).</summary>
    public int Dpi { get; set; }

    /// <summary>Fills a missing tooltip rect with the automatic band above the slot. Returns true when it changed.</summary>
    public bool EnsureTooltipRect(RectI virtualScreen)
    {
        if (TooltipRect is { IsValid: true } || SlotRect is not { IsValid: true } slot) return false;
        var band = Calibration.SetupWizard.TooltipBandFor(slot, virtualScreen);
        if (!band.IsValid) return false;
        TooltipRect = band;
        return true;
    }

    /// <summary>True when a slot region and both samples are present.</summary>
    public bool IsCalibrated() => SlotRect is { IsValid: true } && LitSample != null && DimSample != null;

    /// <summary>True when an anchor rectangle and a matching envelope sample are present.</summary>
    public bool HasAnchor() => BuildAnchorMatcher(0) != null;

    /// <summary>Builds the anchor matcher, or null when there is no anchor, the envelope is missing or its size differs from the rectangle.</summary>
    public AnchorMatcher? BuildAnchorMatcher(double margin)
    {
        if (AnchorRect is not { IsValid: true } r || AnchorSample == null) return null;
        var min = AnchorSample.ToMinBuffer();
        var max = AnchorSample.ToMaxBuffer();
        if (min == null || max == null || min.Width != r.W || min.Height != r.H || max.Width != r.W || max.Height != r.H) return null;
        return new AnchorMatcher(min, max, margin);
    }

    public CalibrationProfile Clone() => new()
    {
        Name = Name,
        SlotRect = SlotRect,
        TooltipRect = TooltipRect,
        LitSample = LitSample?.Clone(),
        DimSample = DimSample?.Clone(),
        AnchorRect = AnchorRect,
        AnchorSample = AnchorSample?.Clone(),
        ObservedHighlightLagMs = ObservedHighlightLagMs,
        ScreenWidth = ScreenWidth,
        ScreenHeight = ScreenHeight,
        Dpi = Dpi,
    };

    /// <summary>Builds the classifier from the stored samples, or null when a sample is missing or the sizes differ.</summary>
    public SlotClassifier? BuildClassifier(Settings s)
    {
        var lit = LitSample?.ToBuffer();
        var dim = DimSample?.ToBuffer();
        if (lit == null || dim == null || lit.Width != dim.Width || lit.Height != dim.Height) return null;
        return new SlotClassifier(lit, dim, LitSample!.ToMinBuffer(), LitSample.ToMaxBuffer(),
            DimSample!.ToMinBuffer(), DimSample.ToMaxBuffer(),
            s.SlotTolerance, s.MinConfidence, s.MaskDelta, s.LineFraction, s.EnvelopeMargin);
    }
}
