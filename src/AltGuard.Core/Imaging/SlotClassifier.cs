namespace AltGuard.Core.Imaging;

public enum SlotClass { Unknown, Dim, Lit }

public readonly record struct SlotReading(SlotClass Class, double Confidence, double DistLit, double DistDim);

/// <summary>Classifies a captured slot region against calibrated LIT and DIM samples.</summary>
public sealed class SlotClassifier
{
    public const int MinMaskPixels = 16;
    public const double DefaultMaskDelta = 60;
    public const double DefaultLineFraction = 0.7;

    public const double DefaultEnvelopeMargin = 4;

    private readonly PixelBuffer _lit;
    private readonly PixelBuffer _dim;
    private readonly PixelBuffer _litMin, _litMax, _dimMin, _dimMax;
    private readonly double _tolerance;
    private readonly double _minConfidence;
    private readonly double _margin;
    private readonly int[] _mask;

    public SlotClassifier(PixelBuffer litSample, PixelBuffer dimSample, double tolerance, double minConfidence)
        : this(litSample, dimSample, tolerance, minConfidence, DefaultMaskDelta, DefaultLineFraction)
    {
    }

    /// <summary>Mean-only classifier: every sample's envelope is its mean (no margin).</summary>
    public SlotClassifier(PixelBuffer litSample, PixelBuffer dimSample, double tolerance, double minConfidence,
        double maskDelta, double lineFraction)
        : this(litSample, dimSample, null, null, null, null, tolerance, minConfidence, maskDelta, lineFraction, 0)
    {
    }

    /// <summary>
    /// Envelope classifier. Min/max buffers are per-pixel per-channel extremes seen while sampling; a null
    /// (or wrongly sized) buffer falls back to the sample mean. The mask is built from the means.
    /// </summary>
    public SlotClassifier(PixelBuffer litSample, PixelBuffer dimSample,
        PixelBuffer? litMin, PixelBuffer? litMax, PixelBuffer? dimMin, PixelBuffer? dimMax,
        double tolerance, double minConfidence, double maskDelta, double lineFraction, double envelopeMargin)
    {
        _lit = litSample;
        _dim = dimSample;
        _tolerance = tolerance;
        _minConfidence = minConfidence;
        _margin = Math.Max(0, envelopeMargin);
        _litMin = Pick(litMin, litSample);
        _litMax = Pick(litMax, litSample);
        _dimMin = Pick(dimMin, dimSample);
        _dimMax = Pick(dimMax, dimSample);
        if (litSample.Width != dimSample.Width || litSample.Height != dimSample.Height)
        {
            _mask = Array.Empty<int>();
            MaskMode = "full";
            Separation = 0;
            EnvelopeOverlapPercent = 100;
            return;
        }
        _mask = BuildMask(litSample, dimSample, maskDelta, lineFraction, out string mode);
        MaskMode = mode;
        Separation = MeanDiff(litSample, dimSample, _mask);
        EnvelopeOverlapPercent = ComputeOverlap();
    }

    private static PixelBuffer Pick(PixelBuffer? env, PixelBuffer mean)
        => env != null && env.Width == mean.Width && env.Height == mean.Height ? env : mean;

    public int Width => _lit.Width;
    public int Height => _lit.Height;

    /// <summary>Number of pixels used for classification.</summary>
    public int MaskPixelCount => _mask.Length;

    /// <summary>"border" (highlight lines found), "diff" (differing pixels only) or "full" (whole region).</summary>
    public string MaskMode { get; }

    /// <summary>Mean absolute RGB difference (0..255) between LIT and DIM over the mask.</summary>
    public double Separation { get; }

    /// <summary>Percent (0..100) of mask pixels whose LIT and DIM envelopes (incl. margin) overlap in every channel.</summary>
    public double EnvelopeOverlapPercent { get; }

    /// <summary>Pixel indices (y*width+x) of the mask; do not modify.</summary>
    public IReadOnlyList<int> MaskPixels => _mask;

    private double ComputeOverlap()
    {
        if (_mask.Length == 0) return 100;
        byte[] lmin = _litMin.Bgra, lmax = _litMax.Bgra, dmin = _dimMin.Bgra, dmax = _dimMax.Bgra;
        int overlapping = 0;
        for (int k = 0; k < _mask.Length; k++)
        {
            int i = _mask[k] * 4;
            bool all = true;
            for (int c = 0; c < 3 && all; c++)
            {
                if (!(lmin[i + c] - _margin <= dmax[i + c] + _margin && dmin[i + c] - _margin <= lmax[i + c] + _margin))
                    all = false;
            }
            if (all) overlapping++;
        }
        return 100.0 * overlapping / _mask.Length;
    }

    public SlotReading Classify(PixelBuffer frame)
    {
        if (frame.Width != _lit.Width || frame.Height != _lit.Height ||
            _dim.Width != _lit.Width || _dim.Height != _lit.Height)
            return new SlotReading(SlotClass.Unknown, 0, double.NaN, double.NaN);

        double dLit = EnvelopeDist(frame, _litMin, _litMax);
        double dDim = EnvelopeDist(frame, _dimMin, _dimMax);
        double best = Math.Min(dLit, dDim);
        double other = Math.Max(dLit, dDim);
        if (other <= 0) return new SlotReading(SlotClass.Unknown, 0, dLit, dDim); // inside both envelopes: ambiguous
        double conf = (other - best) / Math.Max(other + best, 1e-6);
        if (conf < 0) conf = 0;
        if (conf > 1) conf = 1;
        if (best > _tolerance || conf < _minConfidence)
            return new SlotReading(SlotClass.Unknown, conf, dLit, dDim);
        if (dLit < dDim) return new SlotReading(SlotClass.Lit, conf, dLit, dDim);
        // Safety: a frame that is within tolerance of LIT is never reported as DIM (a match must not read as non-match).
        if (dLit <= _tolerance) return new SlotReading(SlotClass.Unknown, conf, dLit, dDim);
        return new SlotReading(SlotClass.Dim, conf, dLit, dDim);
    }

    private static int[] BuildMask(PixelBuffer lit, PixelBuffer dim, double maskDelta, double lineFraction, out string mode)
    {
        int w = lit.Width, h = lit.Height;
        byte[] pl = lit.Bgra, pd = dim.Bgra;
        var cand = new bool[w * h];
        var rowCount = new int[h];
        var colCount = new int[w];
        int candTotal = 0;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int d = Math.Max(Math.Abs(pl[i] - pd[i]), Math.Max(Math.Abs(pl[i + 1] - pd[i + 1]), Math.Abs(pl[i + 2] - pd[i + 2])));
                if (d >= maskDelta)
                {
                    cand[y * w + x] = true;
                    rowCount[y]++;
                    colCount[x]++;
                    candTotal++;
                }
            }
        }

        var border = new List<int>();
        double rowNeed = lineFraction * w, colNeed = lineFraction * h;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (cand[y * w + x] && (rowCount[y] >= rowNeed || colCount[x] >= colNeed))
                    border.Add(y * w + x);
        if (border.Count >= MinMaskPixels)
        {
            mode = "border";
            return border.ToArray();
        }

        if (candTotal >= MinMaskPixels)
        {
            var diff = new int[candTotal];
            int n = 0;
            for (int p = 0; p < cand.Length; p++) if (cand[p]) diff[n++] = p;
            mode = "diff";
            return diff;
        }

        var all = new int[w * h];
        for (int p = 0; p < all.Length; p++) all[p] = p;
        mode = "full";
        return all;
    }

    private double EnvelopeDist(PixelBuffer f, PixelBuffer min, PixelBuffer max)
    {
        if (_mask.Length == 0) return 255.0;
        byte[] pf = f.Bgra, pmin = min.Bgra, pmax = max.Bgra;
        double sum = 0;
        for (int k = 0; k < _mask.Length; k++)
        {
            int i = _mask[k] * 4;
            for (int c = 0; c < 3; c++)
            {
                int v = pf[i + c];
                double lo = pmin[i + c] - _margin, hi = pmax[i + c] + _margin;
                if (v < lo) sum += lo - v;
                else if (v > hi) sum += v - hi;
            }
        }
        return sum / (3.0 * _mask.Length);
    }

    private static double MeanDiff(PixelBuffer a, PixelBuffer b, int[] mask)
    {
        if (mask.Length == 0) return 255.0;
        byte[] pa = a.Bgra, pb = b.Bgra;
        long sum = 0;
        for (int k = 0; k < mask.Length; k++)
        {
            int i = mask[k] * 4;
            sum += Math.Abs(pa[i] - pb[i]) + Math.Abs(pa[i + 1] - pb[i + 1]) + Math.Abs(pa[i + 2] - pb[i + 2]);
        }
        return sum / (3.0 * mask.Length);
    }

    /// <summary>Mean absolute RGB difference (0..255) over the whole region.</summary>
    public static double Distance(PixelBuffer a, PixelBuffer b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return 255.0;
        int n = a.Width * a.Height;
        long sum = 0;
        byte[] pa = a.Bgra, pb = b.Bgra;
        for (int p = 0; p < n; p++)
        {
            int i = p * 4;
            sum += Math.Abs(pa[i] - pb[i]) + Math.Abs(pa[i + 1] - pb[i + 1]) + Math.Abs(pa[i + 2] - pb[i + 2]);
        }
        return sum / (3.0 * n);
    }

    /// <summary>Mean LIT/DIM difference over the discriminative mask (warn in the UI when below 8).</summary>
    public static double ComputeSeparation(PixelBuffer lit, PixelBuffer dim)
    {
        if (lit.Width != dim.Width || lit.Height != dim.Height) return 255.0;
        return new SlotClassifier(lit, dim, 30, 0.25).Separation;
    }

    public static PixelBuffer Average(IReadOnlyList<PixelBuffer> frames)
    {
        if (frames.Count == 0) throw new ArgumentException("No frames", nameof(frames));
        var first = frames[0];
        var result = new PixelBuffer(first.Width, first.Height);
        int n = result.Bgra.Length;
        var acc = new int[n];
        foreach (var f in frames)
        {
            if (f.Width != first.Width || f.Height != first.Height)
                throw new ArgumentException("Frame size mismatch", nameof(frames));
            for (int i = 0; i < n; i++) acc[i] += f.Bgra[i];
        }
        int c = frames.Count;
        for (int i = 0; i < n; i++) result.Bgra[i] = (byte)((acc[i] + c / 2) / c);
        return result;
    }
}
