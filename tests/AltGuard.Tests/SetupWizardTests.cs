using AltGuard.Core.Calibration;
using AltGuard.Core.Config;
using AltGuard.Core.Imaging;

namespace AltGuard.Tests;

public class SetupWizardTests
{
    private static SetupWizard New() => new("F8", "F6", "F7");

    private static PixelBuffer Solid(byte b, byte g, byte r)
    {
        var buf = new PixelBuffer(10, 10);
        for (int i = 0; i < buf.Bgra.Length; i += 4) { buf.Bgra[i] = b; buf.Bgra[i + 1] = g; buf.Bgra[i + 2] = r; buf.Bgra[i + 3] = 255; }
        return buf;
    }

    [Fact]
    public void SuccessPath()
    {
        var w = New();
        Assert.False(w.Active);
        w.Start(null);
        Assert.Equal(WizardStep.Slot, w.Step);
        Assert.Contains("Setup 1/4", w.Message);
        w.OnSlotResult(new RectI(1, 2, 80, 160));
        Assert.Equal(WizardStep.Lit, w.Step);
        Assert.Contains("2/4", w.Message);
        w.BeginSampling();
        Assert.True(w.Busy);
        Assert.Contains("Sampling", w.Message);
        w.OnLitSampled();
        Assert.Equal(WizardStep.Dim, w.Step);
        Assert.Contains("zzz", w.Message);
        w.BeginSampling();
        w.OnDimSampled(null);
        Assert.Equal(WizardStep.Finish, w.Step);
        Assert.Contains("4/4", w.Message);
        w.OnFinish(false);
        Assert.Equal(WizardStep.Done, w.Step);
        Assert.False(w.Active);
        Assert.Equal("Setup complete – press F6 to arm", w.Message);
    }

    [Fact]
    public void FinishMentionsMatchingItem()
    {
        var w = New();
        w.Start(null);
        w.OnSlotResult(new RectI(1, 2, 80, 160));
        w.BeginSampling(); w.OnLitSampled();
        w.BeginSampling(); w.OnDimSampled(null);
        w.OnFinish(true);
        Assert.Contains("(your item already matches!)", w.Message);
    }

    [Fact]
    public void SlotNotFoundRetries()
    {
        var w = New();
        w.Start(null);
        w.OnSlotResult(null);
        Assert.Equal(WizardStep.Slot, w.Step);
        Assert.Contains("Couldn't find the item slot", w.Message);
        w.OnSlotResult(new RectI(1, 2, 80, 160));
        Assert.Equal(WizardStep.Lit, w.Step);
        Assert.DoesNotContain("Couldn't find", w.Message);
    }

    [Fact]
    public void ValidationFailureReturnsToStep2()
    {
        var w = New();
        w.Start(null);
        w.OnSlotResult(new RectI(1, 2, 80, 160));
        w.BeginSampling(); w.OnLitSampled();
        w.BeginSampling();
        w.OnDimSampled("LIT and DIM look the same – did the search change between the two steps?");
        Assert.Equal(WizardStep.Lit, w.Step);
        Assert.False(w.Busy);
        Assert.Contains("look the same", w.Message);
        Assert.Contains("2/4", w.Message);
    }

    [Fact]
    public void CancelRestoresPreviousProfile()
    {
        var w = New();
        var prev = new CalibrationProfile { Name = "Mine", SlotRect = new RectI(5, 6, 70, 80) };
        w.Start(prev);
        prev.SlotRect = new RectI(0, 0, 1, 1); // later mutation must not leak into the snapshot
        w.OnSlotResult(new RectI(1, 2, 80, 160));
        var restored = w.Cancel();
        Assert.Equal(WizardStep.Idle, w.Step);
        Assert.False(w.Active);
        Assert.NotNull(restored);
        Assert.Equal("Mine", restored!.Name);
        Assert.Equal(new RectI(5, 6, 70, 80), restored.SlotRect);
    }

    [Fact]
    public void SampleFailureStaysOnStep()
    {
        var w = New();
        w.Start(null);
        w.OnSlotResult(new RectI(1, 2, 80, 160));
        w.BeginSampling();
        w.OnSampleFailed();
        Assert.Equal(WizardStep.Lit, w.Step);
        Assert.False(w.Busy);
    }

    [Fact]
    public void ValidateRejectsNullAndIdenticalSamples()
    {
        Assert.NotNull(SetupWizard.Validate(null, SlotClass.Dim));
        var same = new SlotClassifier(Solid(40, 40, 40), Solid(40, 40, 40), 30, 0.25);
        var msg = SetupWizard.Validate(same, SlotClass.Dim);
        Assert.NotNull(msg);
        Assert.Contains("look the same", msg);
    }

    [Fact]
    public void ValidateAcceptsRealFixtures()
    {
        static PixelBuffer Load(string name)
        {
            byte[] d = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".bgra"));
            int w = BitConverter.ToInt32(d, 0), h = BitConverter.ToInt32(d, 4);
            var px = new byte[w * h * 4];
            Buffer.BlockCopy(d, 8, px, 0, px.Length);
            return new PixelBuffer(w, h, px);
        }
        var c = new SlotClassifier(Load("flask_hovered_match"), Load("flask_hovered_not_match"), 30, 0.25);
        Assert.Null(SetupWizard.Validate(c, SlotClass.Dim));
        Assert.NotNull(SetupWizard.Validate(c, SlotClass.Lit));
    }
}
