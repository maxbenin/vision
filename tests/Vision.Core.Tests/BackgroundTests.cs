using OpenCvSharp;

using Vision.Core.Backgrounds;
using Vision.Core.Segmentation;
using Vision.Core.Video;

namespace Vision.Core.Tests;

public sealed class BackgroundTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("vision-tests-").FullName;

    [Fact]
    public void VideoBackground_PlaysMp4_OnThisPlatform()
    {
        // Fundos em vídeo dependem do FFmpeg dentro do runtime nativo do OpenCV.
        var path = WriteVideo("loop.mp4", frames: 15);

        using var background = new VideoBackground(path);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (background.CurrentFrame is null && DateTime.UtcNow < deadline)
            Thread.Sleep(20);

        Assert.NotNull(background.CurrentFrame);
        Assert.Equal(OutputFormat.BufferSize, background.CurrentFrame!.Length);
    }

    [Fact]
    public void Thumbnails_AreValidPng_ForImageAndVideo()
    {
        var image = Path.Combine(_dir, "photo.png");
        using (var mat = TestImages.Split(640, 360))
            Cv2.ImWrite(image, mat);
        var video = WriteVideo("clip.mp4", frames: 5);

        foreach (var file in new[] { image, video })
        {
            var item = BackgroundLibrary.Import(file);
            try
            {
                Assert.NotNull(item.ThumbnailPng);
                using var decoded = Cv2.ImDecode(item.ThumbnailPng!, ImreadModes.Color);
                Assert.Equal(192, decoded.Width);
                Assert.Equal(108, decoded.Height);
            }
            finally
            {
                File.Delete(item.FilePath!);
            }
        }
    }

    [Fact]
    public void BackgroundMatter_RunsOnCpu()
    {
        using var matter = new BackgroundMatter(AppPaths.MattingModel);
        var alpha = matter.Process(new byte[BackgroundMatter.Width * BackgroundMatter.Height * 3]);

        Assert.Equal("CPU", matter.Provider);
        Assert.Equal(BackgroundMatter.Width * BackgroundMatter.Height, alpha.Length);
    }

    [Fact]
    public void BackgroundMatter_FallsBackToCpu_WhenGpuProviderIsUnavailable()
    {
        // O pacote de CPU não traz CUDA: o provedor falha e a sessão tem que voltar para a CPU.
        using var matter = new BackgroundMatter(AppPaths.MattingModel, ExecutionProviders.Cuda);

        Assert.Equal("CPU", matter.Provider);
        matter.Process(new byte[BackgroundMatter.Width * BackgroundMatter.Height * 3]);
    }

    private string WriteVideo(string name, int frames)
    {
        var path = Path.Combine(_dir, name);
        using (var writer = new VideoWriter(path, FourCC.MP4V, 15, new Size(320, 180)))
        {
            Assert.True(writer.IsOpened(), "VideoWriter não abriu: FFmpeg ausente no runtime do OpenCV?");
            using var frame = TestImages.Split(320, 180);
            for (int i = 0; i < frames; i++)
                writer.Write(frame);
        }
        return path;
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
