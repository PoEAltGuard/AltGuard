using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using AltGuard.Capture;
using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Core.Imaging;

namespace AltGuard.Engine;

/// <summary>
/// Diagnostics: records every captured slot and tooltip frame (plus a larger area around the slot) for
/// <see cref="RecordMs"/> after each of the next N passed clicks, then writes PNGs and a CSV on a background thread.
/// All Start/Stop/OnClick/Record calls come from the engine thread; <see cref="Status"/> may be read from any thread.
/// Reads screen pixels only.
/// </summary>
internal sealed class ClickRecorder : IDisposable
{
    public const double RecordMs = 1000;
    private const int MaxFramesPerClick = 400;
    private const int AreaMargin = 60;

    private sealed class Frame
    {
        public int Index;
        public double Ms;
        public PixelBuffer? Slot, Tip, Area;
        public SlotClass Class;
        public double Confidence, DLit, DDim, Score;
        public string State = "";
    }

    private sealed class Session
    {
        public string Dir = "";
        public List<Frame> Frames = new();
    }

    private readonly RegionCapturer _areaCap = new();
    private readonly ConcurrentBag<Frame> _pool = new();
    private readonly BlockingCollection<Session> _writeQueue = new();
    private Thread? _writer;
    private Session? _session;
    private double _clickMs;
    private int _total, _done, _nextNumber;
    private int _pending;
    private volatile string _status = "";
    private volatile bool _savedAny;
    private volatile bool _active;

    public static string DebugRoot => Path.Combine(AppContext.BaseDirectory, "debug");

    /// <summary>True while it waits for clicks or records one.</summary>
    public bool Active => _active;

    public string Status => _status;

    public void Start(int clicks)
    {
        if (_session != null) Finish();
        _total = Math.Max(1, clicks);
        _done = 0;
        _nextNumber = 1;
        _savedAny = false;
        _active = true;
        UpdateStatus();
    }

    /// <summary>Stops recording; a click in progress is saved with what was captured so far.</summary>
    public void Stop()
    {
        if (_session != null) Finish();
        _total = 0;
        _active = false;
        UpdateStatus();
    }

    /// <summary>A click passed at <paramref name="clickMs"/>. Begins a recording session when one is due.</summary>
    public void OnClick(double clickMs)
    {
        if (!_active) return;
        if (_session != null) Finish();
        if (_done >= _total) return;
        _clickMs = clickMs;
        string name = "click_" + _nextNumber.ToString(CultureInfo.InvariantCulture) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        _session = new Session { Dir = Path.Combine(DebugRoot, name) };
        _nextNumber++;
        UpdateStatus();
    }

    /// <summary>Called after the gate processed the frame. Copies the buffers; allocation only happens while recording.</summary>
    public void Record(double t, PixelBuffer? slot, PixelBuffer? tip, RectI? slotRect, SlotReading reading, double score, GateState state)
    {
        var s = _session;
        if (s == null) return;
        double ms = t - _clickMs;
        if (ms > RecordMs || s.Frames.Count >= MaxFramesPerClick)
        {
            Finish();
            return;
        }
        if (!_pool.TryTake(out var f)) f = new Frame();
        f.Index = s.Frames.Count;
        f.Ms = ms;
        f.Slot = CopyInto(f.Slot, slot);
        f.Tip = CopyInto(f.Tip, tip);
        PixelBuffer? area = null;
        if (slotRect is { IsValid: true } sr)
        {
            var vs = SystemInformation.VirtualScreen;
            var rect = RectOps.Inflate(sr, AreaMargin, new RectI(vs.X, vs.Y, vs.Width, vs.Height));
            if (rect.IsValid && _areaCap.Capture(rect)) area = _areaCap.Buffer;
        }
        f.Area = CopyInto(f.Area, area);
        f.Class = reading.Class;
        f.Confidence = reading.Confidence;
        f.DLit = reading.DistLit;
        f.DDim = reading.DistDim;
        f.Score = score;
        f.State = state.ToString();
        s.Frames.Add(f);
    }

    private static PixelBuffer? CopyInto(PixelBuffer? dst, PixelBuffer? src)
    {
        if (src == null) return null;
        if (dst == null || dst.Width != src.Width || dst.Height != src.Height) dst = new PixelBuffer(src.Width, src.Height);
        dst.CopyFrom(src);
        return dst;
    }

    private void Finish()
    {
        var s = _session;
        _session = null;
        if (s == null) return;
        _done++;
        if (_done >= _total) _active = false;
        Interlocked.Increment(ref _pending);
        EnsureWriter();
        _writeQueue.Add(s);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (_active && _done < _total)
            _status = "Recording click " + (_done + 1).ToString(CultureInfo.InvariantCulture) + "/" + _total.ToString(CultureInfo.InvariantCulture) + "…";
        else if (Volatile.Read(ref _pending) > 0)
            _status = "Saving…";
        else if (_savedAny)
            _status = "Saved to debug\\";
        else
            _status = "";
    }

    private void EnsureWriter()
    {
        if (_writer != null) return;
        _writer = new Thread(WriteLoop) { Name = "AltGuard.Recorder", IsBackground = true, Priority = ThreadPriority.BelowNormal };
        _writer.Start();
    }

    private void WriteLoop()
    {
        foreach (var s in _writeQueue.GetConsumingEnumerable())
        {
            string? error = null;
            try { Save(s); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException or ArgumentException)
            {
                error = "Could not save debug files: " + ex.Message;
            }
            foreach (var f in s.Frames) _pool.Add(f);
            if (error != null) _status = error;
            if (Interlocked.Decrement(ref _pending) == 0 && error == null)
            {
                _savedAny = true;
                if (!_active) _status = "Saved to debug\\";
            }
        }
    }

    private static void Save(Session s)
    {
        Directory.CreateDirectory(s.Dir);
        var c = CultureInfo.InvariantCulture;
        var csv = new StringBuilder("frame,msSinceClick,slotClass,confidence,dLit,dDim,changeScore,state\n");
        foreach (var f in s.Frames)
        {
            int ms = Math.Max(0, (int)Math.Round(f.Ms));
            string suffix = f.Index.ToString("000", c) + "_" + ms.ToString("0000", c) + ".png";
            if (f.Slot != null) SavePng(f.Slot, Path.Combine(s.Dir, "slot_" + suffix));
            if (f.Tip != null) SavePng(f.Tip, Path.Combine(s.Dir, "tooltip_" + suffix));
            if (f.Area != null) SavePng(f.Area, Path.Combine(s.Dir, "area_" + suffix));
            csv.Append(f.Index.ToString(c)).Append(',')
               .Append(f.Ms.ToString("F1", c)).Append(',')
               .Append(f.Class.ToString()).Append(',')
               .Append(f.Confidence.ToString("F3", c)).Append(',')
               .Append(f.DLit.ToString("F2", c)).Append(',')
               .Append(f.DDim.ToString("F2", c)).Append(',')
               .Append(f.Score.ToString("F2", c)).Append(',')
               .Append(f.State).Append('\n');
        }
        File.WriteAllText(Path.Combine(s.Dir, "frames.csv"), csv.ToString());
    }

    private static void SavePng(PixelBuffer b, string path)
    {
        using var bmp = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = b.Width * 4;
            for (int y = 0; y < b.Height; y++)
                System.Runtime.InteropServices.Marshal.Copy(b.Bgra, y * rowBytes, data.Scan0 + y * data.Stride, rowBytes);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        bmp.Save(path, ImageFormat.Png);
    }

    public void Dispose()
    {
        _areaCap.Dispose();
        _writeQueue.CompleteAdding();
    }
}
