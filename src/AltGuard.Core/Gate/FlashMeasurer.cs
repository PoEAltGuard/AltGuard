namespace AltGuard.Core.Gate;

/// <summary>Collects flash durations and suggests a match-hold time.</summary>
public sealed class FlashMeasurer
{
    private readonly List<double> _samples = new();
    public bool Active { get; private set; }
    public IReadOnlyList<double> Samples => _samples;

    public void Start() { _samples.Clear(); Active = true; }
    public void Stop() { Active = false; }

    public void Add(double durationMs)
    {
        if (Active) _samples.Add(durationMs);
    }

    public double? SuggestedHoldMs(double pollIntervalMs)
    {
        if (_samples.Count == 0) return null;
        double max = 0;
        foreach (var s in _samples) if (s > max) max = s;
        double raw = max + Math.Max(50, 0.25 * max) + 2 * pollIntervalMs;
        return Math.Ceiling(raw / 10.0) * 10.0;
    }
}
