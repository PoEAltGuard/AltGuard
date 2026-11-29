namespace AltGuard.Core.Imaging;

/// <summary>Accumulates frames into a mean image plus per-pixel per-channel min and max images.</summary>
public sealed class SampleAccumulator
{
    private long[]? _sum;
    private byte[]? _min, _max;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Count { get; private set; }

    public void Add(PixelBuffer frame)
    {
        byte[] px = frame.Bgra;
        if (Count == 0)
        {
            Width = frame.Width;
            Height = frame.Height;
            _sum = new long[px.Length];
            _min = (byte[])px.Clone();
            _max = (byte[])px.Clone();
        }
        else if (frame.Width != Width || frame.Height != Height)
        {
            throw new ArgumentException("Frame size mismatch", nameof(frame));
        }
        long[] sum = _sum!;
        byte[] mn = _min!, mx = _max!;
        for (int i = 0; i < px.Length; i++)
        {
            byte v = px[i];
            sum[i] += v;
            if (v < mn[i]) mn[i] = v;
            if (v > mx[i]) mx[i] = v;
        }
        Count++;
    }

    public void Reset()
    {
        _sum = null;
        _min = _max = null;
        Count = 0;
    }

    public void Build(out PixelBuffer mean, out PixelBuffer min, out PixelBuffer max)
    {
        if (Count == 0) throw new InvalidOperationException("No frames");
        var m = new byte[_sum!.Length];
        for (int i = 0; i < m.Length; i++) m[i] = (byte)((_sum[i] + Count / 2) / Count);
        mean = new PixelBuffer(Width, Height, m);
        min = new PixelBuffer(Width, Height, (byte[])_min!.Clone());
        max = new PixelBuffer(Width, Height, (byte[])_max!.Clone());
    }
}
