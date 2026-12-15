using OpenCvSharp;

using Vision.Core.Backgrounds;
using Vision.Core.Effects.Teleport;
using Vision.Core.Localization;
using Vision.Core.Segmentation;
using Vision.Core.Sources;
using Vision.Core.Video;

namespace Vision.Core.Tests;

/// <summary>Fundo virtual de ponta a ponta: arquivo -> RVM na CPU -> pipeline -> quadro de saída.</summary>
public sealed class BackgroundControllerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("vision-bg-").FullName;
    private readonly FramePipeline _pipeline = new();
    private readonly List<string> _status = [];
    private readonly BackgroundController _controller;

    public BackgroundControllerTests()
    {
        _controller = new BackgroundController(_pipeline, () => BackgroundMatter.CreateDefault(useGpu: false));
        _controller.StatusChanged += s => { lock (_status) _status.Add(s); };
    }

    [Fact]
    public async Task Apply_ImageBackground_ReplacesEmptyScene()
    {
        var item = BackgroundLibrary.FromFile(WriteImage("red.png", TestImages.Red));

        Assert.True(await _controller.ApplyAsync(item));
        Assert.True(_controller.IsActive);
        Assert.Equal("CPU", _controller.Provider);
        Assert.Null(_controller.ProviderError);
        Assert.Same(item, _controller.Current);

        // Cena cinza sem ninguém: a segmentação não acha pessoa e o fundo vermelho aparece.
        var frame = await RunUntil(f => TestImages.IsRed(f, 100, 100) && TestImages.IsRed(f, 1180, 620));
        Assert.True(TestImages.IsRed(frame, 640, 360));
        Assert.True(_pipeline.MattingMs > 0);
        Assert.Contains(_status, s => s.Contains("red") && s.Contains("CPU"));
    }

    [Fact]
    public async Task Apply_None_TurnsBackgroundOff()
    {
        await _controller.ApplyAsync(BackgroundLibrary.FromFile(WriteImage("red.png", TestImages.Red)));

        Assert.True(await _controller.ApplyAsync(BackgroundItem.None));

        Assert.False(_controller.IsActive);
        Assert.True(_controller.Current.IsNone);
        var frame = await RunUntil(f => TestImages.Pixel(f, 100, 100) is { R: > 100 and < 160 });
        Assert.False(TestImages.IsRed(frame, 100, 100));
    }

    [Fact]
    public async Task Apply_BrokenFile_ReportsAndStaysOff()
    {
        var path = Path.Combine(_dir, "broken.png");
        File.WriteAllText(path, "not an image");

        Assert.False(await _controller.ApplyAsync(BackgroundLibrary.FromFile(path)));

        Assert.False(_controller.IsActive);
        Assert.True(_controller.Current.IsNone);
        var prefix = Loc.T("Backgrounds.SetFailed", "");
        Assert.Contains(_status, s => s.StartsWith(prefix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Apply_VideoBackground_Works()
    {
        var path = Path.Combine(_dir, "loop.mp4");
        using (var writer = new VideoWriter(path, FourCC.MP4V, 15, new Size(320, 180)))
        using (var red = new Mat(180, 320, MatType.CV_8UC3, TestImages.Red))
        {
            for (int i = 0; i < 10; i++)
                writer.Write(red);
        }

        var item = BackgroundLibrary.FromFile(path);
        Assert.True(item.IsVideo);
        Assert.True(await _controller.ApplyAsync(item));

        await RunUntil(f => TestImages.Pixel(f, 100, 100) is { R: > 180, G: < 80, B: < 80 });
    }

    [Fact]
    public async Task GpuThatFails_FallsBackToCpu_AndSaysWhy()
    {
        using var controller = new BackgroundController(_pipeline, () => new BackgroundMatter(
            AppPaths.MattingModel, _ => throw new DllNotFoundException("libcuda.so.1 not found")));
        var status = new List<string>();
        controller.StatusChanged += status.Add;

        Assert.True(await controller.ApplyAsync(BackgroundLibrary.FromFile(WriteImage("red.png", TestImages.Red))));

        Assert.Equal("CPU", controller.Provider);
        Assert.Equal("libcuda.so.1 not found", controller.ProviderError);
        Assert.Contains(status, s => s.Contains("libcuda.so.1 not found"));
    }

    [Fact]
    public async Task ReloadModel_KeepsTheBackground()
    {
        var item = BackgroundLibrary.FromFile(WriteImage("red.png", TestImages.Red));
        await _controller.ApplyAsync(item);

        await _controller.ReloadModelAsync(() => BackgroundMatter.CreateDefault(useGpu: false));

        Assert.True(_controller.IsActive);
        Assert.Equal(item.FilePath, _controller.Current.FilePath);
        await RunUntil(f => TestImages.IsRed(f, 100, 100));
    }

    [Fact]
    public async Task Teleport_NeedsBackground()
    {
        Assert.False(_controller.ToggleTeleport());
        Assert.Contains(_status, s => s == Loc.T("Teleport.HintNeedsBackground"));
        Assert.Equal(TeleportEffect.State.Visible, _pipeline.Teleport.Current);

        await _controller.ApplyAsync(BackgroundLibrary.FromFile(WriteImage("red.png", TestImages.Red)));
        Assert.True(_controller.ToggleTeleport());
        Assert.Equal(TeleportEffect.State.Vanishing, _pipeline.Teleport.Current);

        // Trocar de fundo cancela um teletransporte pela metade.
        await _controller.ApplyAsync(BackgroundItem.None);
        Assert.Equal(TeleportEffect.State.Visible, _pipeline.Teleport.Current);
    }

    [Fact]
    public void FromFile_RejectsUnsupportedAndMissing()
    {
        var text = Path.Combine(_dir, "notes.txt");
        File.WriteAllText(text, "x");
        Assert.Throws<NotSupportedException>(() => BackgroundLibrary.FromFile(text));
        Assert.Throws<FileNotFoundException>(() => BackgroundLibrary.FromFile(Path.Combine(_dir, "missing.png")));
    }

    private string WriteImage(string name, Scalar color)
    {
        var path = Path.Combine(_dir, name);
        using var image = new Mat(720, 1280, MatType.CV_8UC3, color);
        Cv2.ImWrite(path, image);
        return path;
    }

    /// <summary>Manda quadros cinza ao pipeline até um sair como esperado (no máximo 30 s).</summary>
    private async Task<byte[]> RunUntil(Func<byte[], bool> done)
    {
        byte[]? last = null;
        var gray = new byte[1280 * 720 * 3];
        Array.Fill(gray, (byte)128);
        void OnFrame(byte[] f) => Volatile.Write(ref last, (byte[])f.Clone());
        _pipeline.FrameReady += OnFrame;
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline)
            {
                _pipeline.Submit(new VideoFrame(gray, 1280, 720, PixelFormat.Bgr24));
                await Task.Delay(40);
                if (Volatile.Read(ref last) is { } frame && done(frame))
                    return frame;
            }
        }
        finally
        {
            _pipeline.FrameReady -= OnFrame;
        }
        Assert.Fail("O pipeline não chegou ao quadro esperado em 30 s.");
        return null!;
    }

    public void Dispose()
    {
        _controller.Dispose();
        _pipeline.Dispose();
        Directory.Delete(_dir, recursive: true);
    }
}
