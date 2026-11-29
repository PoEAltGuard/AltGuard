using System.Text;

namespace AltGuard.Core.Audio;

/// <summary>Builds the built-in match chime as an in-memory WAV file.</summary>
public static class ChimeSynth
{
    public const int SampleRate = 44100;

    /// <summary>About 150 ms, mono, 44.1 kHz, 16-bit PCM WAV: a 880 Hz then a 1320 Hz tone with a short attack and decay. Amplitude scales with <paramref name="volume"/> (0-100).</summary>
    public static byte[] Build(int volume)
    {
        const double durationS = 0.15;
        int n = (int)(SampleRate * durationS);
        double amp = 0.8 * 32767.0 * Math.Clamp(volume, 0, 100) / 100.0;
        int dataBytes = n * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var w = new BinaryWriter(ms, Encoding.ASCII, true);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + dataBytes);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);            // PCM
        w.Write((short)1);            // mono
        w.Write(SampleRate);
        w.Write(SampleRate * 2);      // byte rate
        w.Write((short)2);            // block align
        w.Write((short)16);           // bits per sample
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(dataBytes);
        int half = n / 2;
        for (int i = 0; i < n; i++)
        {
            bool second = i >= half;
            int local = second ? i - half : i;
            int len = second ? n - half : half;
            double freq = second ? 1320.0 : 880.0;
            double t = local / (double)SampleRate;
            double attack = Math.Min(1.0, local / (SampleRate * 0.004));
            double decay = Math.Pow(1.0 - local / (double)len, 1.5);
            double v = Math.Sin(2 * Math.PI * freq * t) * attack * decay;
            w.Write((short)Math.Round(v * amp));
        }
        w.Flush();
        return ms.ToArray();
    }
}
