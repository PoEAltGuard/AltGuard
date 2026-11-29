namespace AltGuard.Core.Config;

public sealed class AppConfig
{
    /// <summary>Config format version; 0 = written before versioning (settle-time defaults migrated on load).</summary>
    public int Version { get; set; }
    public Settings Settings { get; set; } = new();
    public List<CalibrationProfile> Profiles { get; set; } = new();
    public List<Preset> Presets { get; set; } = new();
}
