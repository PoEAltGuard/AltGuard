using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Core.Imaging;
using AltGuard.Core.Logging;

namespace AltGuard.Tests;

public class ConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "altguard-test-" + Guid.NewGuid().ToString("N"));

    public ConfigTests() { Directory.CreateDirectory(_dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public void FlashMeasurer_SuggestionMath()
    {
        var m = new FlashMeasurer();
        Assert.Null(m.SuggestedHoldMs(5));
        m.Start();
        m.Add(100); m.Add(120); m.Add(80);
        // 120 + max(50, 30) + 10 = 180 -> 180
        Assert.Equal(180, m.SuggestedHoldMs(5));
        m.Add(200);
        // 200 + 50 + 10 = 260
        Assert.Equal(260, m.SuggestedHoldMs(5));
        m.Add(333);
        // 333 + 83.25 + 10 = 426.25 -> 430
        Assert.Equal(430, m.SuggestedHoldMs(5));
        m.Stop();
        m.Add(1000);
        Assert.Equal(5, m.Samples.Count);
    }

    [Theory]
    [InlineData("F6", 0u, 0x75)]
    [InlineData("Ctrl+Shift+F7", 6u, 0x76)]
    [InlineData("alt+a", 1u, 0x41)]
    [InlineData("Win+NumPad5", 8u, 0x65)]
    [InlineData("Ctrl+`", 2u, 0xC0)]
    [InlineData("PageDown", 0u, 0x22)]
    public void HotkeySpec_Parses(string text, uint mods, int vk)
    {
        Assert.True(HotkeySpec.TryParse(text, out var m, out var k));
        Assert.Equal(mods, m);
        Assert.Equal(vk, k);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Shift")]
    [InlineData("F6+F7")]
    [InlineData("Bogus")]
    public void HotkeySpec_RejectsInvalid(string text)
    {
        Assert.False(HotkeySpec.TryParse(text, out _, out _));
    }

    [Fact]
    public void ConfigStore_RoundTrip()
    {
        string path = Path.Combine(_dir, "cfg.json");
        var cfg = ConfigStore.Defaults();
        cfg.Settings.TimeoutMs = 1234;
        cfg.Presets.Add(new Preset { Name = "p", Regex = "abc|def", Notes = "n" });
        var buf = new PixelBuffer(2, 2);
        buf.Bgra[3] = 255;
        cfg.Profiles[0].SlotRect = new RectI(1, 2, 3, 4);
        cfg.Profiles[0].LitSample = SampleData.FromBuffer(buf);
        ConfigStore.Save(path, cfg);
        ConfigStore.Save(path, cfg); // overwrite path
        var back = ConfigStore.Load(path);
        Assert.Equal(1234, back.Settings.TimeoutMs);
        Assert.Single(back.Presets);
        Assert.Equal("abc|def", back.Presets[0].Regex);
        Assert.Equal(new RectI(1, 2, 3, 4), back.Profiles[0].SlotRect);
        Assert.Equal(buf.Bgra, back.Profiles[0].LitSample!.ToBuffer()!.Bgra);
    }

    [Fact]
    public void ConfigStore_CorruptFile_ReturnsDefaults_AndBacksUp()
    {
        string path = Path.Combine(_dir, "bad.json");
        File.WriteAllText(path, "{ not json");
        var cfg = ConfigStore.Load(path);
        Assert.NotEmpty(cfg.Profiles);
        Assert.True(File.Exists(path + ".bad"));
        Assert.NotNull(ConfigStore.Load(Path.Combine(_dir, "missing.json")));
    }

    [Fact]
    public void ConfigStore_ImportsBareArrayAndWrappedObject()
    {
        string a = Path.Combine(_dir, "a.json");
        File.WriteAllText(a, "[{\"name\":\"x\",\"regex\":\"r1\",\"notes\":\"\"}]");
        var l = ConfigStore.ImportPresets(a);
        Assert.Single(l);
        Assert.Equal("r1", l[0].Regex);

        string b = Path.Combine(_dir, "b.json");
        File.WriteAllText(b, "{\"presets\":[{\"name\":\"y\",\"regex\":\"r2\"}]}");
        var l2 = ConfigStore.ImportPresets(b);
        Assert.Equal("y", l2[0].Name);

        string c = Path.Combine(_dir, "c.json");
        ConfigStore.ExportPresets(c, l.Concat(l2));
        Assert.Equal(2, ConfigStore.ImportPresets(c).Count);
    }

    [Fact]
    public void DecisionLog_RingAndFile()
    {
        var log = new DecisionLog();
        for (int i = 0; i < 2100; i++) log.Add(i, "Open", "Dim", 1, 0, "m" + i);
        var snap = log.Snapshot();
        Assert.Equal(2000, snap.Length);
        Assert.Equal("m2099", snap[^1].Message);
        string path = Path.Combine(_dir, "log.txt");
        log.FlushToFile(path);
        Assert.Equal(2100, File.ReadAllLines(path).Length);
    }

    [Fact]
    public void ConfigMigration_OldDefaultTooltipSettle250_BecomesCurrentDefault_AndIsSaved()
    {
        string path = Path.Combine(_dir, "old.json");
        File.WriteAllText(path, "{\"settings\":{\"tooltipSettleMs\":250,\"timeoutMs\":1500},\"profiles\":[{\"name\":\"Default\"}],\"presets\":[]}");
        var cfg = ConfigStore.Load(path);
        Assert.Equal(40, cfg.Settings.TooltipSettleMs);
        Assert.Equal(2, cfg.Settings.TooltipStableFrames);
        Assert.Equal(ConfigStore.CurrentVersion, cfg.Version);
        Assert.Contains("\"tooltipSettleMs\": 40", File.ReadAllText(path));
        Assert.Equal(40, ConfigStore.Load(path).Settings.TooltipSettleMs);
    }

    [Fact]
    public void ConfigMigration_V2Defaults_BecomeFasterV3Defaults()
    {
        string path = Path.Combine(_dir, "v2.json");
        File.WriteAllText(path, "{\"version\":2,\"settings\":{\"tooltipSettleMs\":80,\"tooltipStableFrames\":3},\"profiles\":[{\"name\":\"Default\"}]}");
        var cfg = ConfigStore.Load(path);
        Assert.Equal(40, cfg.Settings.TooltipSettleMs);
        Assert.Equal(2, cfg.Settings.TooltipStableFrames);
        Assert.Equal(ConfigStore.CurrentVersion, ConfigStore.Load(path).Version);
    }

    [Fact]
    public void ConfigMigration_V3ChangeThreshold2_BecomesSmallDigitSensitiveDefault()
    {
        string path = Path.Combine(_dir, "v3.json");
        File.WriteAllText(path, "{\"version\":3,\"settings\":{\"changeThresholdPercent\":2.0},\"profiles\":[{\"name\":\"Default\"}]}");
        Assert.Equal(0.05, ConfigStore.Load(path).Settings.ChangeThresholdPercent);
        File.WriteAllText(path, "{\"version\":3,\"settings\":{\"changeThresholdPercent\":1.0},\"profiles\":[{\"name\":\"Default\"}]}");
        Assert.Equal(1.0, ConfigStore.Load(path).Settings.ChangeThresholdPercent);
    }

    [Fact]
    public void ConfigMigration_V2CustomValues_AreKept()
    {
        string path = Path.Combine(_dir, "v2custom.json");
        File.WriteAllText(path, "{\"version\":2,\"settings\":{\"tooltipSettleMs\":120,\"tooltipStableFrames\":4},\"profiles\":[{\"name\":\"Default\"}]}");
        var cfg = ConfigStore.Load(path);
        Assert.Equal(120, cfg.Settings.TooltipSettleMs);
        Assert.Equal(4, cfg.Settings.TooltipStableFrames);
    }

    [Fact]
    public void ConfigMigration_KeepsOtherValues_AndDoesNotRepeat()
    {
        string path = Path.Combine(_dir, "custom.json");
        File.WriteAllText(path, "{\"settings\":{\"tooltipSettleMs\":300},\"profiles\":[{\"name\":\"Default\"}]}");
        Assert.Equal(300, ConfigStore.Load(path).Settings.TooltipSettleMs);

        // A deliberate 250 chosen after the migration is left alone.
        var cfg = ConfigStore.Load(path);
        cfg.Settings.TooltipSettleMs = 250;
        ConfigStore.Save(path, cfg);
        Assert.Equal(250, ConfigStore.Load(path).Settings.TooltipSettleMs);
    }

    [Fact]
    public void Defaults_AreTheNewSettleRule_AndOverlayBelowSlot()
    {
        var cfg = ConfigStore.Defaults();
        Assert.Equal(40, cfg.Settings.TooltipSettleMs);
        Assert.Equal(2, cfg.Settings.TooltipStableFrames);
        Assert.Equal(OverlayPosition.BelowSlot, cfg.Settings.OverlayPosition);
        Assert.Equal(0, cfg.Profiles[0].ObservedHighlightLagMs);
    }

    [Fact]
    public void ConfigStore_RoundTrips_OverlayPosition_AndLearnedLag()
    {
        string path = Path.Combine(_dir, "rt.json");
        var cfg = ConfigStore.Defaults();
        cfg.Settings.OverlayPosition = OverlayPosition.RightOfSlot;
        cfg.Profiles[0].ObservedHighlightLagMs = 123.5;
        ConfigStore.Save(path, cfg);
        Assert.Contains("\"overlayPosition\": \"RightOfSlot\"", File.ReadAllText(path));
        var back = ConfigStore.Load(path);
        Assert.Equal(OverlayPosition.RightOfSlot, back.Settings.OverlayPosition);
        Assert.Equal(123.5, back.Profiles[0].ObservedHighlightLagMs);
        Assert.Equal(123.5, back.Profiles[0].Clone().ObservedHighlightLagMs);
    }
}
