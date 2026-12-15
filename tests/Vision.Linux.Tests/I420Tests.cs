using Vision.Core.Video;
using Vision.Linux.VirtualCam;

using static Vision.Linux.Tests.TestFrames;

namespace Vision.Linux.Tests;

public class I420Tests
{
    [Theory]
    // BT.601 de faixa limitada, o que o OpenCV usa em BGR2YUV_I420.
    [InlineData(0, 0, 255, 82, 90, 240)]   // vermelho
    [InlineData(0, 255, 0, 145, 54, 34)]   // verde
    [InlineData(255, 0, 0, 41, 240, 110)]  // azul
    [InlineData(0, 0, 0, 16, 128, 128)]    // preto
    public void FromBgr_WritesPlanarYuv420IntoGivenBuffer(byte b, byte g, byte r, int y, int u, int v)
    {
        var i420 = new byte[I420Size];

        I420.FromBgr(Solid(b, g, r), OutputFormat.Width, OutputFormat.Height, i420);

        var center = CenterYuv(i420);
        Assert.InRange(center.Y, y - 2, y + 2);
        Assert.InRange(center.U, u - 2, u + 2);
        Assert.InRange(center.V, v - 2, v + 2);
    }

    [Fact]
    public void FrameSize_Is12BitsPerPixel()
    {
        Assert.Equal(1280 * 720 * 3 / 2, I420.FrameSize(1280, 720));
    }
}
