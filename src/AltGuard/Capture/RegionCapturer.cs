using AltGuard.Core.Config;
using AltGuard.Core.Imaging;
using AltGuard.Native;

namespace AltGuard.Capture;

/// <summary>
/// Captures one small screen region with BitBlt (SRCCOPY, not CAPTUREBLT) into a reused buffer.
/// BitBlt was chosen over Desktop Duplication: for two tiny regions it has lower setup cost, no
/// device-lost handling and costs roughly 1-3 ms per region.
/// </summary>
internal sealed class RegionCapturer : IDisposable
{
    private static readonly object ScreenLock = new();
    private static IntPtr _screenDc;
    private static int _users;

    private IntPtr _memDc;
    private IntPtr _bitmap;
    private IntPtr _oldObj;
    private IntPtr _bits;
    private RectI _rect;
    private bool _disposed;

    public PixelBuffer? Buffer { get; private set; }

    public RegionCapturer()
    {
        lock (ScreenLock)
        {
            if (_users++ == 0) _screenDc = NativeMethods.GetDC(IntPtr.Zero);
        }
    }

    private void Release()
    {
        if (_memDc != IntPtr.Zero)
        {
            if (_oldObj != IntPtr.Zero) NativeMethods.SelectObject(_memDc, _oldObj);
            if (_bitmap != IntPtr.Zero) NativeMethods.DeleteObject(_bitmap);
            NativeMethods.DeleteDC(_memDc);
        }
        _memDc = _bitmap = _oldObj = _bits = IntPtr.Zero;
        Buffer = null;
    }

    private bool Ensure(RectI rect)
    {
        if (_memDc != IntPtr.Zero && _rect == rect && Buffer != null) return true;
        Release();
        if (!rect.IsValid || rect.W > 4096 || rect.H > 4096) return false;
        if (_screenDc == IntPtr.Zero) return false;
        _memDc = NativeMethods.CreateCompatibleDC(_screenDc);
        if (_memDc == IntPtr.Zero) return false;
        var bmi = new NativeMethods.BITMAPINFO();
        bmi.bmiHeader.biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>();
        bmi.bmiHeader.biWidth = rect.W;
        bmi.bmiHeader.biHeight = -rect.H; // top-down
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = 0; // BI_RGB
        _bitmap = NativeMethods.CreateDIBSection(_screenDc, ref bmi, NativeMethods.DIB_RGB_COLORS, out _bits, IntPtr.Zero, 0);
        if (_bitmap == IntPtr.Zero || _bits == IntPtr.Zero)
        {
            Release();
            return false;
        }
        _oldObj = NativeMethods.SelectObject(_memDc, _bitmap);
        Buffer = new PixelBuffer(rect.W, rect.H);
        _rect = rect;
        return true;
    }

    /// <summary>Captures the region into <see cref="Buffer"/>. Returns false on failure.</summary>
    public bool Capture(RectI rect)
    {
        if (_disposed) return false;
        if (!Ensure(rect)) return false;
        if (!NativeMethods.BitBlt(_memDc, 0, 0, rect.W, rect.H, _screenDc, rect.X, rect.Y, NativeMethods.SRCCOPY)) return false;
        var buf = Buffer!;
        System.Runtime.InteropServices.Marshal.Copy(_bits, buf.Bgra, 0, buf.Bgra.Length);
        byte[] px = buf.Bgra;
        for (int i = 3; i < px.Length; i += 4) px[i] = 255;
        return true;
    }

    /// <summary>One-off capture of a region into a fresh buffer; null on failure.</summary>
    public static PixelBuffer? CaptureOnce(RectI rect)
    {
        using var cap = new RegionCapturer();
        return cap.Capture(rect) ? cap.Buffer!.Clone() : null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Release();
        lock (ScreenLock)
        {
            if (--_users == 0 && _screenDc != IntPtr.Zero)
            {
                NativeMethods.ReleaseDC(IntPtr.Zero, _screenDc);
                _screenDc = IntPtr.Zero;
            }
        }
    }
}
