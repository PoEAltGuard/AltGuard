using AltGuard.Core.Imaging;

namespace AltGuard.Tests;

public class SlotMaskTests
{
    private static readonly string[] Items = { "flask", "ring", "map", "ghastly", "2h_6socket" };
    private static readonly string[] Hovers = { "hovered", "not_hovered" };

    private static PixelBuffer Load(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".bgra");
        byte[] data = File.ReadAllBytes(path);
        int w = BitConverter.ToInt32(data, 0);
        int h = BitConverter.ToInt32(data, 4);
        var px = new byte[w * h * 4];
        Buffer.BlockCopy(data, 8, px, 0, px.Length);
        return new PixelBuffer(w, h, px);
    }

    private static void CalibrateAndCheckAll(string item, string hover)
    {
        var c = new SlotClassifier(Load(item + "_" + hover + "_match"), Load(item + "_" + hover + "_not_match"), 30, 0.25);
        Assert.Equal("border", c.MaskMode);
        Assert.True(c.MaskPixelCount > 100, "mask pixels " + c.MaskPixelCount);
        foreach (var it in Items)
            foreach (var hv in Hovers)
            {
                var m = c.Classify(Load(it + "_" + hv + "_match"));
                Assert.True(m.Class == SlotClass.Lit && m.Confidence >= 0.5, it + "_" + hv + "_match: " + m.Class + " " + m.Confidence);
                var n = c.Classify(Load(it + "_" + hv + "_not_match"));
                Assert.True(n.Class == SlotClass.Dim && n.Confidence >= 0.5, it + "_" + hv + "_not_match: " + n.Class + " " + n.Confidence);
            }
    }

    [Fact] public void Fixtures_CalibrateOnFlaskHovered() => CalibrateAndCheckAll("flask", "hovered");
    [Fact] public void Fixtures_CalibrateOnFlaskNotHovered() => CalibrateAndCheckAll("flask", "not_hovered");
    [Fact] public void Fixtures_CalibrateOn2hHovered_CrossItem() => CalibrateAndCheckAll("2h_6socket", "hovered");

    // Currency held on the cursor draws a grey border on valid targets; a match turns it light.
    [Fact]
    public void Fixtures_OrbHeld_CalibrateWithOrb_ClassifiesBothHoverStates()
    {
        var c = new SlotClassifier(Load("orb_hovered_match"), Load("orb_hovered_not_match"), 30, 0.25);
        Assert.Equal("border", c.MaskMode);
        foreach (var hv in Hovers)
        {
            var m = c.Classify(Load("orb_" + hv + "_match"));
            Assert.True(m.Class == SlotClass.Lit && m.Confidence >= 0.5, hv + " match: " + m.Class + " " + m.Confidence);
            var n = c.Classify(Load("orb_" + hv + "_not_match"));
            Assert.True(n.Class == SlotClass.Dim && n.Confidence >= 0.5, hv + " not_match: " + n.Class + " " + n.Confidence);
        }
    }

    // Safety: a match must never read as DIM when the orb state differs from calibration.
    [Fact]
    public void Fixtures_OrbStateMismatch_MatchNeverReadsDim()
    {
        var orbCal = new SlotClassifier(Load("orb_hovered_match"), Load("orb_hovered_not_match"), 30, 0.25);
        var plainCal = new SlotClassifier(Load("flask_hovered_match"), Load("flask_hovered_not_match"), 30, 0.25);
        foreach (var it in Items)
            foreach (var hv in Hovers)
                Assert.NotEqual(SlotClass.Dim, orbCal.Classify(Load(it + "_" + hv + "_match")).Class);
        foreach (var hv in Hovers)
        {
            Assert.NotEqual(SlotClass.Dim, plainCal.Classify(Load("orb_" + hv + "_match")).Class);
            // Orb-held non-match with an orb-less calibration is unreadable -> blocks (fail closed).
            Assert.Equal(SlotClass.Unknown, plainCal.Classify(Load("orb_" + hv + "_not_match")).Class);
        }
    }

    [Fact]
    public void Synthetic_BlobDifferences_UseDiffMode()
    {
        var lit = new PixelBuffer(40, 40);
        var dim = new PixelBuffer(40, 40);
        foreach (var (bx, by) in new[] { (5, 5), (25, 25) })
            for (int y = by; y < by + 4; y++)
                for (int x = bx; x < bx + 4; x++)
                {
                    int i = (y * 40 + x) * 4;
                    lit.Bgra[i] = lit.Bgra[i + 1] = lit.Bgra[i + 2] = 255;
                }
        var c = new SlotClassifier(lit, dim, 30, 0.25);
        Assert.Equal("diff", c.MaskMode);
        Assert.Equal(32, c.MaskPixelCount);
        Assert.Equal(SlotClass.Lit, c.Classify(lit.Clone()).Class);
        Assert.Equal(SlotClass.Dim, c.Classify(dim.Clone()).Class);
    }

    [Fact]
    public void Synthetic_IdenticalSamples_FullModeAndUnknown()
    {
        var a = new PixelBuffer(20, 20);
        var c = new SlotClassifier(a, a.Clone(), 30, 0.25);
        Assert.Equal("full", c.MaskMode);
        Assert.Equal(400, c.MaskPixelCount);
        Assert.Equal(SlotClass.Unknown, c.Classify(a.Clone()).Class);
    }
}
