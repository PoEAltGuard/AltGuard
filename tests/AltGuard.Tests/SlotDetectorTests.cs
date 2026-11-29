using AltGuard.Core.Config;
using AltGuard.Core.Imaging;

namespace AltGuard.Tests;

public class SlotDetectorTests
{
    private const int AreaX = 195, AreaY = 320;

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

    public static IEnumerable<object[]> Cases()
    {
        foreach (var item in new[] { "flask", "2h_6socket", "orb", "ring" })
            foreach (var m in new[] { "match", "not_match" })
                foreach (var (cx, cy) in new[] { (325, 450), (300, 400), (350, 510) })
                    yield return new object[] { "area_" + item + "_hovered_" + m, cx, cy };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void DetectsSlotOnFixtures(string fixture, int cx, int cy)
    {
        var r = SlotDetector.Detect(Load(fixture), AreaX, AreaY, cx, cy);
        Assert.NotNull(r);
        var s = r!.Value;
        Assert.True(s.X <= 283 && s.Y <= 367 && s.X + s.W - 1 >= 365 && s.Y + s.H - 1 >= 531, fixture + " does not contain slot: " + s);
        Assert.True(s.X >= 274 && s.Y >= 358 && s.X + s.W - 1 <= 374 && s.Y + s.H - 1 <= 540, fixture + " too large: " + s);
    }

    [Fact]
    public void BlackAreaReturnsNull()
    {
        var black = new PixelBuffer(260, 260);
        Assert.Null(SlotDetector.Detect(black, AreaX, AreaY, 325, 450));
    }

    [Fact]
    public void CursorOutsideGreenReturnsNull()
    {
        var buf = Load("area_flask_hovered_match");
        Assert.Null(SlotDetector.Detect(buf, AreaX, AreaY, AreaX + 2, AreaY + 2));
        Assert.Null(SlotDetector.Detect(buf, AreaX, AreaY, AreaX - 50, AreaY));
    }
}
