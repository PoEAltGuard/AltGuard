using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using AltGuard.Core.Imaging;

namespace AltGuard.UI;

internal static class ImageUtil
{
    /// <summary>Copies a PixelBuffer into a 32bpp Bitmap (alpha ignored).</summary>
    public static Bitmap ToBitmap(PixelBuffer p)
    {
        var bmp = new Bitmap(p.Width, p.Height, PixelFormat.Format32bppRgb);
        var data = bmp.LockBits(new Rectangle(0, 0, p.Width, p.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (int y = 0; y < p.Height; y++)
            {
                IntPtr dst = data.Scan0 + y * data.Stride;
                System.Runtime.InteropServices.Marshal.Copy(p.Bgra, y * p.Width * 4, dst, p.Width * 4);
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        return bmp;
    }

    /// <summary>Captures the whole virtual screen (all monitors) into a bitmap.</summary>
    public static Bitmap CaptureVirtualScreen()
    {
        var vs = SystemInformation.VirtualScreen;
        var bmp = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(vs.X, vs.Y, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
        return bmp;
    }
}

/// <summary>Draws an image scaled to fit using nearest-neighbour sampling.</summary>
internal sealed class ZoomBox : Control
{
    private Bitmap? _bitmap;

    public ZoomBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.WindowBg;
    }

    public void SetBuffer(PixelBuffer? p)
    {
        var old = _bitmap;
        _bitmap = p == null ? null : ImageUtil.ToBitmap(p);
        old?.Dispose();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_bitmap == null)
        {
            TextRenderer.DrawText(e.Graphics, "no capture", Font, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            DrawBorder(e.Graphics);
            return;
        }
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        float scale = Math.Min((float)ClientSize.Width / _bitmap.Width, (float)ClientSize.Height / _bitmap.Height);
        if (scale <= 0) return;
        float w = _bitmap.Width * scale, h = _bitmap.Height * scale;
        e.Graphics.DrawImage(_bitmap, new RectangleF((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h));
        DrawBorder(e.Graphics);
    }

    private void DrawBorder(Graphics g)
    {
        using var pen = new Pen(Theme.Border);
        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _bitmap?.Dispose(); _bitmap = null; }
        base.Dispose(disposing);
    }
}
