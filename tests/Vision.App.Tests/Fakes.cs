using OpenCvSharp;

using Vision.App.Services;
using Vision.Core.Sources;
using Vision.Core.VirtualCam;

namespace Vision.App.Tests;

internal sealed class FakeFilePicker(string? answer) : IFilePickerService
{
    public IReadOnlyList<string>? LastPatterns { get; private set; }

    public Task<string?> PickFileAsync(string title, string filterName, IReadOnlyList<string> patterns)
    {
        LastPatterns = patterns;
        return Task.FromResult(answer);
    }
}

internal sealed class FakeUrlLauncher : IUrlLauncher
{
    public List<string> Opened { get; } = [];

    public void Open(string url) => Opened.Add(url);
}

internal sealed class FakeVirtualCamera : IVirtualCamera
{
    public int Frames { get; private set; }

    public bool IsConnected => false;

    public void Send(byte[] bgrFrame) => Frames++;

    public void Dispose()
    {
    }
}

/// <summary>Webcam de mentira: um degradê colorido com um círculo, a 30 quadros por segundo.</summary>
internal sealed class FakeWebcam : IVideoSource
{
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public event Action<VideoFrame>? FrameArrived;

    public event Action<string>? Failed
    {
        add { }
        remove { }
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        const int width = 640, height = 480;
        using var image = new Mat(height, width, MatType.CV_8UC3);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                image.Set(y, x, new Vec3b((byte)(255 * x / width), (byte)(120 + 100 * y / height), (byte)(255 - 255 * x / width)));
        Cv2.Circle(image, new Point(320, 260), 110, new Scalar(60, 200, 255), -1, LineTypes.AntiAlias);
        var data = new byte[width * height * 3];
        System.Runtime.InteropServices.Marshal.Copy(image.Data, data, 0, data.Length);

        _loop = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                FrameArrived?.Invoke(new VideoFrame(data, width, height, PixelFormat.Bgr24));
                await Task.Delay(33);
            }
        });
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_loop is not null)
            await _loop;
    }
}
