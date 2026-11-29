namespace AltGuard.Core.Config;

/// <summary>Small pure helpers for screen rectangles.</summary>
public static class RectOps
{
    public static int Right(RectI r) => r.X + r.W;

    public static int Bottom(RectI r) => r.Y + r.H;

    /// <summary>Intersection of <paramref name="r"/> with <paramref name="bounds"/>; an empty rect (W or H 0) when they do not overlap.</summary>
    public static RectI Clamp(RectI r, RectI bounds)
    {
        int x0 = Math.Max(r.X, bounds.X);
        int y0 = Math.Max(r.Y, bounds.Y);
        int x1 = Math.Min(Right(r), Right(bounds));
        int y1 = Math.Min(Bottom(r), Bottom(bounds));
        return new RectI(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>Grows <paramref name="r"/> by <paramref name="px"/> on every side, clamped to <paramref name="bounds"/>.</summary>
    public static RectI Inflate(RectI r, int px, RectI bounds)
        => Clamp(new RectI(r.X - px, r.Y - px, r.W + 2 * px, r.H + 2 * px), bounds);
}
