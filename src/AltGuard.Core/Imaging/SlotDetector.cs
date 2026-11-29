using AltGuard.Core.Config;

namespace AltGuard.Core.Imaging;

/// <summary>
/// Finds the hovered stash slot in a screen capture. A hovered slot has a dark-green background; the
/// connected green region that contains the cursor gives the slot rectangle.
/// </summary>
public static class SlotDetector
{
    public const int MinSize = 20;
    public const int MaxSize = 500;
    public const int Expand = 4;

    private static bool IsBackground(byte[] px, int i)
    {
        int b = px[i], g = px[i + 1], r = px[i + 2];
        return g >= 18 && g <= 60 && r <= 20 && b <= 25 && g > r + 10 && g > b + 10;
    }

    /// <summary>Returns the slot rectangle in screen coordinates, or null when no suitable slot contains the cursor.</summary>
    public static RectI? Detect(PixelBuffer area, int areaScreenX, int areaScreenY, int cursorScreenX, int cursorScreenY)
    {
        int w = area.Width, h = area.Height;
        int cx = cursorScreenX - areaScreenX, cy = cursorScreenY - areaScreenY;
        if (cx < 0 || cy < 0 || cx >= w || cy >= h) return null;

        byte[] px = area.Bgra;
        var visited = new bool[w * h];
        var stack = new int[w * h];
        int bestCount = 0, bx0 = 0, by0 = 0, bx1 = 0, by1 = 0;

        for (int start = 0; start < visited.Length; start++)
        {
            if (visited[start] || !IsBackground(px, start * 4)) continue;
            int sp = 0;
            stack[sp++] = start;
            visited[start] = true;
            int count = 0, minX = w, minY = h, maxX = -1, maxY = -1;
            while (sp > 0)
            {
                int p = stack[--sp];
                int x = p % w, y = p / w;
                count++;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
                if (x > 0 && !visited[p - 1] && IsBackground(px, (p - 1) * 4)) { visited[p - 1] = true; stack[sp++] = p - 1; }
                if (x < w - 1 && !visited[p + 1] && IsBackground(px, (p + 1) * 4)) { visited[p + 1] = true; stack[sp++] = p + 1; }
                if (y > 0 && !visited[p - w] && IsBackground(px, (p - w) * 4)) { visited[p - w] = true; stack[sp++] = p - w; }
                if (y < h - 1 && !visited[p + w] && IsBackground(px, (p + w) * 4)) { visited[p + w] = true; stack[sp++] = p + w; }
            }
            if (cx < minX || cx > maxX || cy < minY || cy > maxY) continue;
            if (count > bestCount)
            {
                bestCount = count;
                bx0 = minX; by0 = minY; bx1 = maxX; by1 = maxY;
            }
        }

        if (bestCount == 0) return null;
        int bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
        if (bw < MinSize || bh < MinSize || bw > MaxSize || bh > MaxSize) return null;
        if (bestCount < 0.3 * bw * bh) return null;

        int x0 = Math.Max(0, bx0 - Expand), y0 = Math.Max(0, by0 - Expand);
        int x1 = Math.Min(w - 1, bx1 + Expand), y1 = Math.Min(h - 1, by1 + Expand);
        return new RectI(areaScreenX + x0, areaScreenY + y0, x1 - x0 + 1, y1 - y0 + 1);
    }
}
