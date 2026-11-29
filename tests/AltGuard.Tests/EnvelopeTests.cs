using AltGuard.Core.Config;
using AltGuard.Core.Imaging;

namespace AltGuard.Tests;

public class EnvelopeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "altguard-env-" + Guid.NewGuid().ToString("N"));

    public EnvelopeTests() { Directory.CreateDirectory(_dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private const int S = 24;

    private static PixelBuffer Frame(int r, int g, int b)
    {
        var p = new PixelBuffer(S, S);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                bool border = x == 0 || y == 0 || x == S - 1 || y == S - 1;
                int i = (y * S + x) * 4;
                p.Bgra[i] = (byte)(border ? b : 40);
                p.Bgra[i + 1] = (byte)(border ? g : 40);
                p.Bgra[i + 2] = (byte)(border ? r : 40);
                p.Bgra[i + 3] = 255;
            }
        return p;
    }

    private static PixelBuffer Grey(int offset) => Frame(115 + offset, 118 + offset, 102 + offset);
    private static readonly PixelBuffer LitFrame = Frame(205, 190, 165);

    private static SampleAccumulator Accumulate(IEnumerable<PixelBuffer> frames)
    {
        var a = new SampleAccumulator();
        foreach (var f in frames) a.Add(f);
        return a;
    }

    private static SlotClassifier Build(SampleAccumulator lit, SampleAccumulator dim, double tol = 30, double margin = 4, double maskDelta = 60)
    {
        lit.Build(out var lm, out var ln, out var lx);
        dim.Build(out var dm, out var dn, out var dx);
        return new SlotClassifier(lm, dm, ln, lx, dn, dx, tol, 0.25, maskDelta, 0.7, margin);
    }

    private static IEnumerable<PixelBuffer> PulseDim()
    {
        for (int k = 0; k < 30; k++) yield return Grey((int)Math.Round(-20 + 40.0 * k / 29));
    }

    [Fact]
    public void Pulse_EnvelopeClassifiesAllPhases_MeanOnlyDoesNot()
    {
        var c = Build(Accumulate(new[] { LitFrame }), Accumulate(PulseDim()));
        Assert.Equal("border", c.MaskMode);
        for (int off = -20; off <= 20; off++)
        {
            var r = c.Classify(Grey(off));
            Assert.True(r.Class == SlotClass.Dim && r.Confidence >= 0.5, "offset " + off + ": " + r.Class + " " + r.Confidence);
        }
        Assert.Equal(SlotClass.Lit, c.Classify(LitFrame).Class);

        var meanOnly = new SlotClassifier(LitFrame, Grey(0), 10, 0.25);
        Assert.Equal(SlotClass.Dim, meanOnly.Classify(Grey(0)).Class);
        Assert.Equal(SlotClass.Unknown, meanOnly.Classify(Grey(20)).Class);
        Assert.Equal(SlotClass.Unknown, meanOnly.Classify(Grey(-20)).Class);
    }

    [Fact]
    public void FrameOutsideBothEnvelopes_IsUnknown()
    {
        var c = Build(Accumulate(new[] { LitFrame }), Accumulate(PulseDim()));
        Assert.Equal(SlotClass.Unknown, c.Classify(Frame(20, 20, 20)).Class);
        Assert.Equal(SlotClass.Unknown, c.Classify(Frame(0, 255, 0)).Class);
    }

    [Fact]
    public void OverlappingEnvelopes_ReportOverlap()
    {
        var separate = Build(Accumulate(new[] { LitFrame }), Accumulate(PulseDim()));
        Assert.Equal(0, separate.EnvelopeOverlapPercent);

        var wide = new List<PixelBuffer> { Grey(0), Frame(200, 190, 165) };
        var c = Build(Accumulate(new[] { LitFrame }), Accumulate(wide));
        Assert.True(c.EnvelopeOverlapPercent > 10, "overlap " + c.EnvelopeOverlapPercent);
    }

    [Fact]
    public void LitPulsingDownToDimLevel_NeverReadsDim()
    {
        var litFrames = new List<PixelBuffer>();
        for (int d = 0; d <= 90; d += 3) litFrames.Add(Frame(205 - d, 190 - d, 165 - d));
        var c = Build(Accumulate(litFrames), Accumulate(new[] { Grey(0) }), maskDelta: 30);
        Assert.True(c.EnvelopeOverlapPercent > 10);
        for (int d = 0; d <= 90; d++)
        {
            var r = c.Classify(Frame(205 - d, 190 - d, 165 - d));
            Assert.NotEqual(SlotClass.Dim, r.Class);
        }
        Assert.Equal(SlotClass.Unknown, c.Classify(Grey(0)).Class);
        Assert.NotEqual(SlotClass.Dim, c.Classify(Grey(2)).Class);
    }

    [Fact]
    public void WithinLitTolerance_NeverDim()
    {
        var lit = Frame(205, 205, 205);
        var dim = Frame(170, 170, 170);
        var c = new SlotClassifier(lit, dim, 30, 0.25, 20, 0.7);
        var r = c.Classify(Frame(180, 180, 180));
        Assert.True(r.DistLit <= 30 && r.DistDim < r.DistLit && r.Confidence >= 0.25);
        Assert.Equal(SlotClass.Unknown, r.Class);
    }

    [Fact]
    public void NonPulsing_GenuineNonMatchStillDim()
    {
        var c = new SlotClassifier(LitFrame, Grey(0), 30, 0.25);
        var r = c.Classify(Grey(3));
        Assert.Equal(SlotClass.Dim, r.Class);
        Assert.True(r.Confidence >= 0.5);
        var e = Build(Accumulate(new[] { LitFrame }), Accumulate(new[] { Grey(0) }));
        Assert.Equal(SlotClass.Dim, e.Classify(Grey(3)).Class);
        Assert.Equal(SlotClass.Lit, e.Classify(LitFrame).Class);
    }

    private static PixelBuffer Load(string name)
    {
        byte[] data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".bgra"));
        int w = BitConverter.ToInt32(data, 0), h = BitConverter.ToInt32(data, 4);
        var px = new byte[w * h * 4];
        Buffer.BlockCopy(data, 8, px, 0, px.Length);
        return new PixelBuffer(w, h, px);
    }

    [Fact]
    public void Fixtures_OrbEnvelopeWithMeanOnly_ClassifiesAll()
    {
        var lit = Load("orb_hovered_match");
        var dim = Load("orb_hovered_not_match");
        var c = new SlotClassifier(lit, dim, lit, lit, dim, dim, 30, 0.25, 60, 0.7, 4);
        Assert.Equal("border", c.MaskMode);
        foreach (var hv in new[] { "hovered", "not_hovered" })
        {
            var m = c.Classify(Load("orb_" + hv + "_match"));
            Assert.True(m.Class == SlotClass.Lit && m.Confidence >= 0.5, hv + " match: " + m.Class + " " + m.Confidence);
            var n = c.Classify(Load("orb_" + hv + "_not_match"));
            Assert.True(n.Class == SlotClass.Dim && n.Confidence >= 0.5, hv + " not_match: " + n.Class + " " + n.Confidence);
        }
    }

    [Fact]
    public void ConfigStore_RoundTrip_WithEnvelope()
    {
        string path = Path.Combine(_dir, "env.json");
        var cfg = ConfigStore.Defaults();
        var acc = Accumulate(PulseDim());
        acc.Build(out var mean, out var min, out var max);
        cfg.Profiles[0].DimSample = SampleData.FromEnvelope(mean, min, max);
        cfg.Settings.EnvelopeMargin = 7;
        cfg.Settings.SampleDurationMs = 2000;
        ConfigStore.Save(path, cfg);
        var back = ConfigStore.Load(path);
        var d = back.Profiles[0].DimSample!;
        Assert.Equal(mean.Bgra, d.ToBuffer()!.Bgra);
        Assert.Equal(min.Bgra, d.ToMinBuffer()!.Bgra);
        Assert.Equal(max.Bgra, d.ToMaxBuffer()!.Bgra);
        Assert.Equal(7, back.Settings.EnvelopeMargin);
        Assert.Equal(2000, back.Settings.SampleDurationMs);
        var clone = back.Profiles[0].Clone();
        Assert.Equal(d.MinBase64, clone.DimSample!.MinBase64);
        Assert.Equal(d.MaxBase64, clone.DimSample.MaxBase64);
    }

    [Fact]
    public void ConfigStore_LoadsOldProfileWithoutEnvelope()
    {
        string path = Path.Combine(_dir, "old.json");
        string b64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 255 });
        File.WriteAllText(path, "{\"profiles\":[{\"name\":\"Default\",\"litSample\":{\"width\":1,\"height\":1,\"bgraBase64\":\""
            + b64 + "\"},\"dimSample\":{\"width\":1,\"height\":1,\"bgraBase64\":\"" + b64 + "\"}}]}");
        var back = ConfigStore.Load(path);
        var lit = back.Profiles[0].LitSample!;
        Assert.Null(lit.MinBase64);
        Assert.Null(lit.ToMinBuffer());
        Assert.Equal(new byte[] { 1, 2, 3, 255 }, lit.ToBuffer()!.Bgra);
        Assert.Equal(1500, back.Settings.SampleDurationMs);
        Assert.Equal(4, back.Settings.EnvelopeMargin);
        Assert.NotNull(back.Profiles[0].BuildClassifier(back.Settings));
    }
}
