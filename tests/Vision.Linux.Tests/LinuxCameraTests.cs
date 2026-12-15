using System.Collections.Concurrent;

using OpenCvSharp;

using Vision.Core.Engine;
using Vision.Core.Localization;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Core.Video;
using Vision.Core.VirtualCam;
using Vision.Linux.Sources;

using static Vision.Linux.Tests.TestFrames;

namespace Vision.Linux.Tests;

/// <summary>A webcam da fase 3 sem webcam: leitores falsos e um arquivo de vídeo lido pelo OpenCV.</summary>
public sealed class LinuxCameraTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("vision-cam-").FullName;

    /// <summary>Leitor falso: entrega <paramref name="frames"/> quadros de 640x480 e depois falha.</summary>
    private sealed class FakeCapture(int frames, Scalar color) : IFrameCapture
    {
        private int _left = frames;

        public string Description => "FAKE 640x480";

        public bool Disposed { get; private set; }

        public bool Read(Mat frame)
        {
            if (Interlocked.Decrement(ref _left) < 0) return false;
            frame.Create(480, 640, MatType.CV_8UC3);
            frame.SetTo(color);
            Thread.Sleep(5);
            return true;
        }

        public void Dispose() => Disposed = true;
    }

    [Fact]
    public async Task DeliversBgrFrames_AndReportsMode()
    {
        var capture = new FakeCapture(int.MaxValue, new Scalar(255, 0, 0));
        var camera = new LinuxCamera("/dev/video0", _ => capture, _ => true);
        var frames = new ConcurrentQueue<VideoFrame>();
        camera.FrameArrived += f => frames.Enqueue(f with { Data = f.Data.ToArray() });

        await camera.StartAsync();
        await WaitUntil(() => frames.Count >= 3);
        await camera.DisposeAsync();

        Assert.True(frames.TryPeek(out var first));
        Assert.Equal((640, 480, PixelFormat.Bgr24), (first.Width, first.Height, first.Format));
        Assert.Equal(640 * 480 * 3, first.Data.Length);
        Assert.Equal((255, 0, 0), (first.Data[0], first.Data[1], first.Data[2]));
        Assert.Equal("FAKE 640x480", camera.Mode);
        Assert.True(capture.Disposed);
    }

    [Fact]
    public async Task Unplugged_FailsWithDisconnectedMessage()
    {
        var present = true;
        var camera = new LinuxCamera("/dev/video0", _ => new FakeCapture(5, new Scalar(0, 255, 0)), _ => present);
        var failed = new TaskCompletionSource<string>();
        camera.Failed += m => failed.TrySetResult(m);
        camera.FrameArrived += _ => present = false; // a webcam "sai" depois do primeiro quadro

        await camera.StartAsync();
        var message = await failed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await camera.DisposeAsync();

        Assert.Equal(Loc.T("Camera.Disconnected"), message);
    }

    [Fact]
    public async Task Stalled_FailsAfterTimeout()
    {
        var camera = new LinuxCamera("/dev/video0", _ => new FakeCapture(2, new Scalar(0, 0, 255)), _ => true)
        {
            StallTimeout = TimeSpan.FromMilliseconds(200),
        };
        var failed = new TaskCompletionSource<string>();
        camera.Failed += m => failed.TrySetResult(m);

        await camera.StartAsync();
        var message = await failed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await camera.DisposeAsync();

        Assert.Equal(Loc.T("Camera.Unavailable"), message);
    }

    [Fact]
    public async Task OpenFailure_ThrowsWithMessage()
    {
        var missing = new LinuxCamera("/dev/video0", _ => null, _ => false);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => missing.StartAsync());
        Assert.Equal(Loc.T("Camera.Unavailable"), ex.Message);

        var broken = new LinuxCamera("/dev/video0", _ => null, _ => true);
        ex = await Assert.ThrowsAsync<InvalidOperationException>(() => broken.StartAsync());
        Assert.Equal(Loc.T("Camera.OpenFailed"), ex.Message);
    }

    [Fact]
    public async Task NoFirstFrame_ThrowsAndReleasesCapture()
    {
        var capture = new FakeCapture(0, default);
        var camera = new LinuxCamera("/dev/video0", _ => capture, _ => true) { StallTimeout = TimeSpan.FromMilliseconds(100) };

        await Assert.ThrowsAsync<InvalidOperationException>(() => camera.StartAsync());
        Assert.True(capture.Disposed);
    }

    [Fact]
    public async Task RealDeviceThatDoesNotExist_ThrowsUnavailable()
    {
        var camera = new LinuxCamera("/dev/video-que-nao-existe");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => camera.StartAsync());
        Assert.Equal(Loc.T("Camera.Unavailable"), ex.Message);
    }

    [Fact]
    public async Task ReadsVideoFileThroughOpenCv()
    {
        var video = WriteVideo(Path.Combine(_dir, "azul.avi"), frames: 15, new Scalar(255, 0, 0));
        var camera = new LinuxCamera(video, OpenCvFrameCapture.OpenFile, File.Exists);
        var frames = new ConcurrentQueue<VideoFrame>();
        camera.FrameArrived += f => frames.Enqueue(f with { Data = f.Data.ToArray() });

        await camera.StartAsync();
        await WaitUntil(() => frames.Count >= 10);
        await camera.DisposeAsync();

        Assert.True(frames.TryPeek(out var f));
        Assert.Equal((320, 240), (f.Width, f.Height));
        var center = (240 / 2 * 320 + 160) * 3;
        Assert.InRange(f.Data[center], 230, 255);     // B
        Assert.InRange(f.Data[center + 2], 0, 25);    // R
    }

    /// <summary>
    /// Fase 3 inteira menos a webcam real: a fonte local entra no VisionEngine, sai em 1280x720
    /// espelhada na câmera virtual, e a troca para o celular manda o quadro preto.
    /// </summary>
    [Fact]
    public async Task Engine_SwitchesBetweenWebcamAndPhone()
    {
        var output = new RecordingCamera();
        using var engine = new VisionEngine(
            new AppSettings(),
            item => new LinuxCamera(item.Id, _ => new FakeCapture(int.MaxValue, new Scalar(0, 0, 255)), _ => true),
            new VisionEngineOptions { FramesPort = 0, EnableDiscovery = false });
        engine.Start(output);

        var webcam = new VideoSourceItem("/dev/video0", "Webcam", false);
        await engine.SwitchSourceAsync(webcam);
        Assert.True(engine.IsSourceConnected);
        await WaitUntil(() => output.Count(IsRed) >= 3);

        await engine.SwitchSourceAsync(VideoSourceItem.Phone);
        Assert.False(engine.IsSourceConnected);
        Assert.True(IsBlack(output.Last!));

        await engine.SwitchSourceAsync(webcam);
        var before = output.Count(IsRed);
        await WaitUntil(() => output.Count(IsRed) > before);
    }

    [Fact]
    public async Task Engine_ReportsCameraFailure()
    {
        using var engine = new VisionEngine(
            new AppSettings(),
            item => new LinuxCamera(item.Id, _ => null, _ => false),
            new VisionEngineOptions { FramesPort = 0, EnableDiscovery = false });
        var statuses = new ConcurrentQueue<string>();
        engine.StatusChanged += statuses.Enqueue;
        engine.Start(null);

        await engine.SwitchSourceAsync(new VideoSourceItem("/dev/video0", "Webcam", false));

        Assert.False(engine.IsSourceConnected);
        Assert.Contains(Loc.T("Camera.StartFailed", Loc.T("Camera.Unavailable")), statuses);
    }

    // 640x480 vira 1280x720 com faixas pretas nas laterais; o centro mostra a cor da fonte.
    private static readonly int Center = (OutputFormat.Height / 2 * OutputFormat.Width + OutputFormat.Width / 2) * 3;

    private static bool IsRed(byte[] f) => f[Center] < 30 && f[Center + 2] > 220;

    private static bool IsBlack(byte[] f) => f.All(b => b == 0);

    private static string WriteVideo(string path, int frames, Scalar color)
    {
        using var writer = new VideoWriter(path, FourCC.MJPG, 30, new Size(320, 240));
        Assert.True(writer.IsOpened());
        using var frame = new Mat(240, 320, MatType.CV_8UC3, color);
        for (int i = 0; i < frames; i++)
            writer.Write(frame);
        return path;
    }

    private sealed class RecordingCamera : IVirtualCamera
    {
        private readonly ConcurrentQueue<byte[]> _frames = new();

        public byte[]? Last { get; private set; }

        public bool IsConnected => false;

        public void Send(byte[] bgrFrame)
        {
            Assert.Equal(OutputFormat.BufferSize, bgrFrame.Length);
            var copy = bgrFrame.ToArray();
            Last = copy;
            _frames.Enqueue(copy);
            while (_frames.Count > 50) _frames.TryDequeue(out _);
        }

        public int Count(Func<byte[], bool> predicate) => _frames.Count(predicate);

        public void Dispose()
        {
        }
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
