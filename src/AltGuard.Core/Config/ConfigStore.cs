using System.Text.Json;

namespace AltGuard.Core.Config;

public static class ConfigStore
{
    public const int CurrentVersion = 5;
    public const double OldDefaultChangeThresholdPercent = 2.0;
    public const double NewDefaultChangeThresholdPercent = 0.05;
    public const double OldDefaultTooltipSettleMs = 250;
    public const double V2DefaultTooltipSettleMs = 80;
    public const double NewDefaultTooltipSettleMs = 40;
    public const int V2DefaultTooltipStableFrames = 3;
    public const int NewDefaultTooltipStableFrames = 2;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static AppConfig Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return Defaults();
            string json = File.ReadAllText(path);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, Options);
            if (cfg == null) throw new JsonException("null config");
            cfg.Settings ??= new Settings();
            cfg.Profiles ??= new List<CalibrationProfile>();
            cfg.Presets ??= new List<Preset>();
            if (cfg.Profiles.Count == 0) cfg.Profiles.Add(new CalibrationProfile { Name = cfg.Settings.ActiveProfile });
            if (Migrate(cfg))
            {
                try { Save(path, cfg); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* migration is re-applied on next load */ }
            }
            return cfg;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try
            {
                if (File.Exists(path)) File.Copy(path, path + ".bad", true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return Defaults();
        }
    }

    /// <summary>Applies one-time migrations; true when the config changed and should be saved.</summary>
    public static bool Migrate(AppConfig cfg)
    {
        if (cfg.Version >= CurrentVersion) return false;
        var s = cfg.Settings;
        // v1 -> v2: 250 ms settle (old default) -> 80 ms. v2 -> v3: 80 ms / 3 stable frames -> 40 ms / 2.
        // Only values still at the previous default are changed; user-chosen values are kept.
        if (cfg.Version < 2 && s.TooltipSettleMs == OldDefaultTooltipSettleMs) s.TooltipSettleMs = V2DefaultTooltipSettleMs;
        if (cfg.Version < 3)
        {
            if (s.TooltipSettleMs == V2DefaultTooltipSettleMs) s.TooltipSettleMs = NewDefaultTooltipSettleMs;
            if (s.TooltipStableFrames == V2DefaultTooltipStableFrames) s.TooltipStableFrames = NewDefaultTooltipStableFrames;
        }
        // v3 -> v4: rerolls that keep the same mods change only a few digits (0.2-1 % of the band), so the 2 % trigger missed them.
        if (cfg.Version < 4 && s.ChangeThresholdPercent == OldDefaultChangeThresholdPercent) s.ChangeThresholdPercent = NewDefaultChangeThresholdPercent;
        // v4 -> v5: optional per-profile window anchor and the auto-pause settings. Missing fields load as "no anchor" and the defaults, so nothing to convert.
        cfg.Version = CurrentVersion;
        return true;
    }

    public static AppConfig Defaults()
    {
        var cfg = new AppConfig { Version = CurrentVersion };
        cfg.Profiles.Add(new CalibrationProfile { Name = cfg.Settings.ActiveProfile });
        return cfg;
    }

    public static void Save(string path, AppConfig config)
    {
        if (config.Version < CurrentVersion) config.Version = CurrentVersion;
        string json = JsonSerializer.Serialize(config, Options);
        WriteAtomic(path, json);
    }

    public static void ExportPresets(string path, IEnumerable<Preset> presets)
    {
        string json = JsonSerializer.Serialize(presets.ToList(), Options);
        WriteAtomic(path, json);
    }

    public static List<Preset> ImportPresets(string path)
    {
        string json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        JsonElement arr;
        if (doc.RootElement.ValueKind == JsonValueKind.Array) arr = doc.RootElement;
        else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                 doc.RootElement.TryGetProperty("presets", out var p) && p.ValueKind == JsonValueKind.Array) arr = p;
        else throw new JsonException("Expected an array of presets or an object with a 'presets' array.");
        var list = JsonSerializer.Deserialize<List<Preset>>(arr.GetRawText(), Options) ?? new List<Preset>();
        list.RemoveAll(x => x == null);
        foreach (var x in list)
        {
            x.Name ??= "";
            x.Regex ??= "";
            x.Notes ??= "";
        }
        return list;
    }

    private static void WriteAtomic(string path, string content)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }
}
