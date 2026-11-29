namespace AltGuard.Core.Imaging;

/// <summary>
/// <paramref name="Score"/>/<paramref name="StableChanged"/> compare with the pre-click baseline;
/// <paramref name="FrameScore"/>/<paramref name="FrameStable"/> compare with the previous frame (FrameStable is false when there is no previous frame).
/// </summary>
public readonly record struct ChangeResult(double Score, bool StableChanged, double FrameScore = 100.0, bool FrameStable = false);

/// <summary>Detects a stable change of a region versus a baseline (tooltip backup path).</summary>
public sealed class ChangeDetector
{
    private PixelBuffer? _baseline;
    private PixelBuffer? _prev;
    private int _run;

    public int ConfirmFrames { get; set; } = 2;
    public double ThresholdPercent { get; set; } = 0.05;
    public int PixelDelta { get; set; } = 24;

    public bool HasBaseline => _baseline != null;

    /// <summary>Percentage (0..100) of pixels whose luma differs by more than pixelDelta.</summary>
    public static double Score(PixelBuffer baseline, PixelBuffer frame, int pixelDelta = 24)
    {
        if (baseline.Width != frame.Width || baseline.Height != frame.Height) return 100.0;
        byte[] a = baseline.Bgra, b = frame.Bgra;
        int pixels = baseline.Width * baseline.Height;
        int changed = 0;
        for (int p = 0; p < pixels; p++)
        {
            int i = p * 4;
            int la = (299 * a[i + 2] + 587 * a[i + 1] + 114 * a[i]) / 1000;
            int lb = (299 * b[i + 2] + 587 * b[i + 1] + 114 * b[i]) / 1000;
            if (Math.Abs(la - lb) > pixelDelta) changed++;
        }
        return changed * 100.0 / pixels;
    }

    public void Reset(PixelBuffer? baseline)
    {
        _run = 0;
        if (baseline == null) { _baseline = null; return; }
        if (_baseline == null || _baseline.Width != baseline.Width || _baseline.Height != baseline.Height)
            _baseline = baseline.Clone();
        else
            _baseline.CopyFrom(baseline);
    }

    /// <summary>Forgets the previous frame (call after a failed capture so the next frame counts as not stable).</summary>
    public void InvalidatePrevious() => _prev = null;

    public ChangeResult Update(PixelBuffer frame)
    {
        bool havePrev = _prev != null && _prev.Width == frame.Width && _prev.Height == frame.Height;
        double frameScore = havePrev ? Score(_prev!, frame, PixelDelta) : 100.0;
        bool frameStable = havePrev && frameScore < ThresholdPercent;
        double score = 0;
        bool stableChanged = false;
        if (_baseline != null)
        {
            score = Score(_baseline, frame, PixelDelta);
            if (score >= ThresholdPercent)
            {
                if (_run == 0 || !havePrev) _run = 1;
                else if (frameStable) _run++;
                else _run = 1;
            }
            else
            {
                _run = 0;
            }
            stableChanged = _run >= Math.Max(1, ConfirmFrames);
        }
        if (_prev == null || _prev.Width != frame.Width || _prev.Height != frame.Height)
            _prev = frame.Clone();
        else
            _prev.CopyFrom(frame);
        return new ChangeResult(score, stableChanged, frameScore, frameStable);
    }
}
