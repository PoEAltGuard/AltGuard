using AltGuard.Core.Imaging;

namespace AltGuard.Tests;

public class ImagingTests
{
    private static PixelBuffer Solid(int w, int h, byte r, byte g, byte b)
    {
        var p = new PixelBuffer(w, h);
        for (int i = 0; i < p.Bgra.Length; i += 4)
        {
            p.Bgra[i] = b; p.Bgra[i + 1] = g; p.Bgra[i + 2] = r; p.Bgra[i + 3] = 255;
        }
        return p;
    }

    private static PixelBuffer Noisy(PixelBuffer src, int amp, int seed)
    {
        var rnd = new Random(seed);
        var p = src.Clone();
        for (int i = 0; i < p.Bgra.Length; i += 4)
            for (int c = 0; c < 3; c++)
                p.Bgra[i + c] = (byte)Math.Clamp(p.Bgra[i + c] + rnd.Next(-amp, amp + 1), 0, 255);
        return p;
    }

    private static SlotClassifier MakeClassifier(out PixelBuffer lit, out PixelBuffer dim)
    {
        lit = Solid(40, 40, 200, 180, 60);
        dim = Solid(40, 40, 40, 40, 50);
        return new SlotClassifier(lit, dim, 30, 0.25);
    }

    [Fact]
    public void Classifier_LitFrame_IsLitWithHighConfidence()
    {
        var c = MakeClassifier(out var lit, out _);
        var r = c.Classify(lit.Clone());
        Assert.Equal(SlotClass.Lit, r.Class);
        Assert.True(r.Confidence > 0.9);
    }

    [Fact]
    public void Classifier_DimFrame_IsDim()
    {
        var c = MakeClassifier(out _, out var dim);
        var r = c.Classify(dim.Clone());
        Assert.Equal(SlotClass.Dim, r.Class);
        Assert.True(r.Confidence > 0.9);
    }

    [Fact]
    public void Classifier_NoisyLit_IsLit()
    {
        var c = MakeClassifier(out var lit, out _);
        Assert.Equal(SlotClass.Lit, c.Classify(Noisy(lit, 5, 42)).Class);
    }

    [Fact]
    public void Classifier_UnrelatedColour_IsUnknown()
    {
        var c = MakeClassifier(out _, out _);
        Assert.Equal(SlotClass.Unknown, c.Classify(Solid(40, 40, 0, 0, 255)).Class);
    }

    [Fact]
    public void Classifier_Midpoint_IsUnknownByConfidence()
    {
        var c = MakeClassifier(out var lit, out var dim);
        var mid = new PixelBuffer(40, 40);
        for (int i = 0; i < mid.Bgra.Length; i++) mid.Bgra[i] = (byte)((lit.Bgra[i] + dim.Bgra[i]) / 2);
        var r = c.Classify(mid);
        Assert.Equal(SlotClass.Unknown, r.Class);
        Assert.True(r.Confidence < 0.25);
    }

    [Fact]
    public void Classifier_SizeMismatch_IsUnknown()
    {
        var c = MakeClassifier(out _, out _);
        Assert.Equal(SlotClass.Unknown, c.Classify(Solid(10, 10, 200, 180, 60)).Class);
    }

    [Fact]
    public void Classifier_SeparationAndAverage()
    {
        MakeClassifier(out var lit, out var dim);
        Assert.True(SlotClassifier.ComputeSeparation(lit, dim) > 8);
        Assert.Equal(0, SlotClassifier.ComputeSeparation(lit, lit.Clone()), 9);
        var avg = SlotClassifier.Average(new[] { Solid(4, 4, 0, 0, 0), Solid(4, 4, 100, 100, 100) });
        Assert.Equal(50, avg.Bgra[0]);
    }

    [Fact]
    public void Change_IdenticalIsZero_SmallNoiseBelowDeltaIsZero()
    {
        var a = Noisy(Solid(60, 60, 100, 100, 100), 0, 1);
        Assert.Equal(0, ChangeDetector.Score(a, a.Clone()));
        Assert.Equal(0, ChangeDetector.Score(a, Noisy(a, 5, 7), 24));
    }

    [Fact]
    public void Change_SizeMismatch_Is100()
    {
        Assert.Equal(100, ChangeDetector.Score(Solid(4, 4, 0, 0, 0), Solid(5, 5, 0, 0, 0)));
    }

    private static PixelBuffer WithBlock(PixelBuffer baseImg, int x0, int y0, int w, int h, byte v)
    {
        var p = baseImg.Clone();
        for (int y = y0; y < y0 + h; y++)
            for (int x = x0; x < x0 + w; x++)
            {
                int i = (y * p.Width + x) * 4;
                p.Bgra[i] = v; p.Bgra[i + 1] = v; p.Bgra[i + 2] = v;
            }
        return p;
    }

    [Fact]
    public void Change_TextLikeBlock_ScoresAboveThreshold_StableAfterConfirmFrames()
    {
        var baseImg = Solid(100, 50, 20, 20, 20);
        var changed = WithBlock(baseImg, 10, 10, 40, 10, 220);
        Assert.True(ChangeDetector.Score(baseImg, changed) > 2.0);

        var d = new ChangeDetector { ConfirmFrames = 2, ThresholdPercent = 2.0 };
        d.Reset(baseImg);
        var r1 = d.Update(changed);
        Assert.True(r1.Score > 2.0);
        Assert.False(r1.StableChanged);
        var r2 = d.Update(changed.Clone());
        Assert.True(r2.StableChanged);
    }

    [Fact]
    public void Change_TransientSingleFrame_IsNotStable()
    {
        var baseImg = Solid(100, 50, 20, 20, 20);
        var changed = WithBlock(baseImg, 10, 10, 40, 10, 220);
        var d = new ChangeDetector { ConfirmFrames = 2, ThresholdPercent = 2.0 };
        d.Reset(baseImg);
        Assert.False(d.Update(changed).StableChanged);
        Assert.False(d.Update(baseImg.Clone()).StableChanged);
        Assert.False(d.Update(changed.Clone()).StableChanged);
    }

    [Fact]
    public void Change_ChangingEveryFrame_IsNotStable()
    {
        var baseImg = Solid(100, 50, 20, 20, 20);
        var a = WithBlock(baseImg, 0, 0, 40, 10, 220);
        var b = WithBlock(baseImg, 50, 30, 40, 10, 220);
        var d = new ChangeDetector { ConfirmFrames = 2, ThresholdPercent = 2.0 };
        d.Reset(baseImg);
        Assert.False(d.Update(a).StableChanged);
        Assert.False(d.Update(b).StableChanged);
        Assert.True(d.Update(b.Clone()).StableChanged);
    }

    [Fact]
    public void Change_NullBaseline_NeverChanged()
    {
        var d = new ChangeDetector();
        d.Reset(null);
        for (int i = 0; i < 5; i++)
        {
            var r = d.Update(Solid(10, 10, (byte)(i * 40), 0, 0));
            Assert.Equal(0, r.Score);
            Assert.False(r.StableChanged);
        }
    }

    [Fact]
    public void Change_FrameToFrame_StableOnlyWhenFrameEqualsPrevious()
    {
        var a = Solid(100, 50, 20, 20, 20);
        var b = WithBlock(a, 10, 10, 40, 10, 220);
        var d = new ChangeDetector { ConfirmFrames = 2, ThresholdPercent = 2.0 };
        d.Reset(a);
        var r0 = d.Update(a.Clone());
        Assert.False(r0.FrameStable);          // no previous frame yet
        var r1 = d.Update(a.Clone());
        Assert.True(r1.FrameStable);
        Assert.Equal(0, r1.FrameScore);
        var r2 = d.Update(b);                  // tooltip changed versus both baseline and previous frame
        Assert.False(r2.FrameStable);
        Assert.True(r2.FrameScore > 2.0);
        Assert.True(r2.Score > 2.0);
        var r3 = d.Update(b.Clone());          // now equal to previous frame, still different from baseline
        Assert.True(r3.FrameStable);
        Assert.True(r3.Score > 2.0);
        Assert.True(r3.StableChanged);
    }

    [Fact]
    public void Change_FrameToFrame_WorksWithoutBaseline_AndSurvivesReset()
    {
        var a = Solid(40, 40, 10, 10, 10);
        var d = new ChangeDetector();
        d.Reset(null);
        Assert.False(d.Update(a).FrameStable);
        Assert.True(d.Update(a.Clone()).FrameStable);
        d.Reset(a);                            // the click baseline does not forget the previous frame
        Assert.True(d.Update(a.Clone()).FrameStable);
        d.InvalidatePrevious();
        Assert.False(d.Update(a.Clone()).FrameStable);
    }

    // A reroll that keeps the mods changes only a digit: ~60 of 36000 band pixels must still count as a change.
    [Fact]
    public void ChangeDetector_DefaultThreshold_DetectsSingleDigitChange_AndIgnoresNoChange()
    {
        var baseFrame = new PixelBuffer(300, 120);
        var d = new ChangeDetector();
        d.Reset(baseFrame);
        Assert.False(d.Update(baseFrame.Clone()).StableChanged);
        Assert.False(d.Update(baseFrame.Clone()).StableChanged);
        var digit = baseFrame.Clone();
        for (int y = 50; y < 60; y++)
            for (int x = 100; x < 106; x++)
            {
                int i = (y * 300 + x) * 4;
                digit.Bgra[i] = digit.Bgra[i + 1] = digit.Bgra[i + 2] = 200;
            }
        d.Update(digit.Clone());
        Assert.True(d.Update(digit.Clone()).StableChanged);
    }
}
