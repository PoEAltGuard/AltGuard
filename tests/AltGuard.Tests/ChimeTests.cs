using System.Text;
using AltGuard.Core.Audio;
using AltGuard.Core.Config;

namespace AltGuard.Tests;

public class ChimeTests
{
    private static int Peak(byte[] wav)
    {
        int peak = 0;
        for (int i = 44; i + 1 < wav.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(wav, i)));
        return peak;
    }

    [Fact]
    public void Chime_IsAValidShortPcmWav()
    {
        var wav = ChimeSynth.Build(60);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));
        Assert.Equal(1, BitConverter.ToInt16(wav, 20));   // PCM
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));  // bits
        double ms = (wav.Length - 44) / 2 * 1000.0 / ChimeSynth.SampleRate;
        Assert.InRange(ms, 140, 160);
    }

    [Fact]
    public void Chime_AmplitudeScalesWithVolume()
    {
        int quiet = Peak(ChimeSynth.Build(20));
        int loud = Peak(ChimeSynth.Build(100));
        Assert.True(quiet > 0);
        Assert.True(loud > quiet * 3);
        Assert.True(loud <= 32767);
        Assert.Equal(0, Peak(ChimeSynth.Build(0)));
    }

    [Fact]
    public void UnlockHint_ShowsTheConfiguredButtonNextToTheHotkey()
    {
        Assert.Equal("F7 / Right-click", UnlockMouseButtonText.UnlockHint("F7", UnlockMouseButton.Right));
        Assert.Equal("F7", UnlockMouseButtonText.UnlockHint("F7", UnlockMouseButton.None));
        Assert.Equal("F7 / Mouse button 4", UnlockMouseButtonText.UnlockHint("F7", UnlockMouseButton.XButton1));
    }

    [Fact]
    public void NewSettings_HaveTheDocumentedDefaults_AndRoundTrip()
    {
        var s = new Settings();
        Assert.Equal(UnlockMouseButton.Right, s.UnlockMouseButton);
        Assert.True(s.GuardOnlyWhenGameActive);
        Assert.True(s.MatchSoundEnabled);
        Assert.Equal("", s.MatchSoundFile);
        Assert.Equal(60, s.MatchSoundVolume);
        string path = Path.Combine(Path.GetTempPath(), "altguard-chime-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var cfg = ConfigStore.Defaults();
            cfg.Settings.UnlockMouseButton = UnlockMouseButton.XButton2;
            cfg.Settings.MatchSoundVolume = 33;
            ConfigStore.Save(path, cfg);
            Assert.Contains("\"XButton2\"", File.ReadAllText(path));
            var back = ConfigStore.Load(path);
            Assert.Equal(UnlockMouseButton.XButton2, back.Settings.UnlockMouseButton);
            Assert.Equal(33, back.Settings.MatchSoundVolume);
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }
}
