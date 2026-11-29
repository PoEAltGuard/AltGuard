using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace AltGuard.Core.Logging;

public sealed record LogEntry(DateTime Utc, double TimeMs, string State, string Slot, double Confidence, double ChangeScore, string Message)
{
    public string Format()
    {
        var c = CultureInfo.InvariantCulture;
        return string.Join("\t",
            Utc.ToString("HH:mm:ss.fff", c),
            TimeMs.ToString("F1", c),
            State,
            Slot,
            Confidence.ToString("F2", c),
            ChangeScore.ToString("F2", c),
            Message);
    }
}

/// <summary>Producer side is lock-free (engine thread); consumers drain under a lock.</summary>
public sealed class DecisionLog
{
    public const int RingSize = 2000;
    public const long RotateBytes = 1024 * 1024;

    private readonly ConcurrentQueue<LogEntry> _queue = new();
    private readonly LogEntry[] _ring = new LogEntry[RingSize];
    private int _ringStart;
    private int _ringCount;
    private readonly List<LogEntry> _pendingFile = new();
    private readonly object _sync = new();

    public void Add(LogEntry entry) => _queue.Enqueue(entry);

    public void Add(double timeMs, string state, string slot, double confidence, double changeScore, string message)
        => _queue.Enqueue(new LogEntry(DateTime.UtcNow, timeMs, state, slot, confidence, changeScore, message));

    private void Drain()
    {
        while (_queue.TryDequeue(out var e))
        {
            int idx = (_ringStart + _ringCount) % RingSize;
            if (_ringCount == RingSize)
            {
                _ring[_ringStart] = e;
                _ringStart = (_ringStart + 1) % RingSize;
            }
            else
            {
                _ring[idx] = e;
                _ringCount++;
            }
            _pendingFile.Add(e);
        }
    }

    public LogEntry[] Snapshot()
    {
        lock (_sync)
        {
            Drain();
            var result = new LogEntry[_ringCount];
            for (int i = 0; i < _ringCount; i++) result[i] = _ring[(_ringStart + i) % RingSize];
            return result;
        }
    }

    public void FlushToFile(string path)
    {
        lock (_sync)
        {
            Drain();
            if (_pendingFile.Count == 0) return;
            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > RotateBytes)
                {
                    string old = path + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(path, old);
                }
                var sb = new StringBuilder();
                foreach (var e in _pendingFile) sb.Append(e.Format()).Append('\n');
                File.AppendAllText(path, sb.ToString());
                _pendingFile.Clear();
            }
            catch (IOException)
            {
                if (_pendingFile.Count > 10000) _pendingFile.Clear();
            }
            catch (UnauthorizedAccessException)
            {
                if (_pendingFile.Count > 10000) _pendingFile.Clear();
            }
        }
    }
}
