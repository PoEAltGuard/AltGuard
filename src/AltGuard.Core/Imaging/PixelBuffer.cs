namespace AltGuard.Core.Imaging;

/// <summary>A BGRA pixel buffer with stride Width*4.</summary>
public sealed class PixelBuffer
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Bgra { get; }

    public PixelBuffer(int width, int height)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        Width = width;
        Height = height;
        Bgra = new byte[checked(width * height * 4)];
    }

    public PixelBuffer(int width, int height, byte[] bgra)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (bgra.Length != width * height * 4) throw new ArgumentException("Length mismatch", nameof(bgra));
        Width = width;
        Height = height;
        Bgra = bgra;
    }

    public PixelBuffer Clone()
    {
        var c = new PixelBuffer(Width, Height);
        Buffer.BlockCopy(Bgra, 0, c.Bgra, 0, Bgra.Length);
        return c;
    }

    public void CopyFrom(PixelBuffer other)
    {
        if (other.Width != Width || other.Height != Height)
            throw new ArgumentException("Size mismatch", nameof(other));
        Buffer.BlockCopy(other.Bgra, 0, Bgra, 0, Bgra.Length);
    }
}
