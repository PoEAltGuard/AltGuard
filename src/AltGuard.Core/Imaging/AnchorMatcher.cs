namespace AltGuard.Core.Imaging;

/// <summary>Result of looking for the window anchor in a frame. NotCaptured means no anchor capture was made for the frame.</summary>
public enum AnchorState { NotCaptured, Present, Absent, Ambiguous }

/// <summary>
/// Classifies a captured anchor region against the min/max envelope recorded while sampling it. A pixel matches when every
/// colour channel lies inside [min - margin, max + margin]. At least <see cref="PresentFraction"/> of the pixels matching
/// means Present, at most <see cref="AbsentFraction"/> means Absent, anything between (or a size mismatch) is Ambiguous.
/// Callers treat Ambiguous like Present: only a clear Absent can ever pause the guard.
/// </summary>
public sealed class AnchorMatcher
{
    public const double PresentFraction = 0.90;
    public const double AbsentFraction = 0.50;

    private readonly PixelBuffer _min;
    private readonly PixelBuffer _max;
    private readonly int _margin;

    public AnchorMatcher(PixelBuffer envelopeMin, PixelBuffer envelopeMax, double margin)
    {
        if (envelopeMin.Width != envelopeMax.Width || envelopeMin.Height != envelopeMax.Height)
            throw new ArgumentException("Envelope size mismatch");
        _min = envelopeMin;
        _max = envelopeMax;
        _margin = (int)Math.Ceiling(Math.Max(0, margin));
    }

    public int Width => _min.Width;
    public int Height => _min.Height;

    /// <summary>Share (0-1) of pixels inside the widened envelope; NaN when the buffer size differs from the envelope.</summary>
    public double MatchFraction(PixelBuffer frame)
    {
        if (frame.Width != _min.Width || frame.Height != _min.Height) return double.NaN;
        int pixels = _min.Width * _min.Height;
        if (pixels == 0) return double.NaN;
        byte[] f = frame.Bgra, lo = _min.Bgra, hi = _max.Bgra;
        int inside = 0;
        for (int p = 0; p < pixels; p++)
        {
            int i = p * 4;
            bool ok = true;
            for (int c = 0; c < 3 && ok; c++)
            {
                int v = f[i + c];
                if (v < lo[i + c] - _margin || v > hi[i + c] + _margin) ok = false;
            }
            if (ok) inside++;
        }
        return (double)inside / pixels;
    }

    public AnchorState Classify(PixelBuffer frame)
    {
        double fraction = MatchFraction(frame);
        if (double.IsNaN(fraction)) return AnchorState.Ambiguous;
        if (fraction >= PresentFraction) return AnchorState.Present;
        if (fraction <= AbsentFraction) return AnchorState.Absent;
        return AnchorState.Ambiguous;
    }
}
