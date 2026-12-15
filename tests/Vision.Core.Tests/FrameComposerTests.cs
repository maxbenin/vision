using Vision.Core.Video;

using static Vision.Core.Tests.TestImages;

namespace Vision.Core.Tests;

public class FrameComposerTests
{
    [Fact]
    public void Compose_Jpeg_Produces1280x720Bgr_WithLetterbox()
    {
        using var composer = new FrameComposer();
        var output = new byte[OutputFormat.BufferSize];

        // 640x480 (4:3) vira 960x720 centralizado: faixas pretas de 160 px nas laterais.
        Assert.True(composer.Compose(SplitJpeg(640, 480), 0, false, output));

        Assert.Equal(1280 * 720 * 3, output.Length);
        Assert.True(IsBlack(output, 80, 360));
        Assert.True(IsBlack(output, 1200, 360));
        Assert.True(IsRed(output, 400, 360));
        Assert.True(IsBlue(output, 880, 360));
    }

    [Fact]
    public void Compose_InvalidJpeg_ReturnsFalse()
    {
        using var composer = new FrameComposer();
        var output = new byte[OutputFormat.BufferSize];

        Assert.False(composer.Compose([1, 2, 3, 4], 0, false, output));
    }

    [Fact]
    public void Compose_Rotate90_TurnsLeftHalfIntoTopHalf()
    {
        using var composer = new FrameComposer();
        var output = new byte[OutputFormat.BufferSize];

        // 800x400 girado 90° no sentido horário vira 400x800 em pé; escalado para 360x720.
        // A metade esquerda (vermelha) vai para cima, a direita (azul) para baixo.
        Assert.True(composer.Compose(SplitJpeg(800, 400), 90, false, output));

        Assert.True(IsRed(output, 640, 150));
        Assert.True(IsBlue(output, 640, 570));
        Assert.True(IsBlack(output, 300, 360));
        Assert.True(IsBlack(output, 980, 360));
    }

    [Fact]
    public void Compose_Mirror_SwapsLeftAndRight()
    {
        using var composer = new FrameComposer();
        var output = new byte[OutputFormat.BufferSize];

        Assert.True(composer.Compose(SplitJpeg(1280, 720), 0, true, output));

        Assert.True(IsBlue(output, 320, 360));
        Assert.True(IsRed(output, 960, 360));
    }
}
