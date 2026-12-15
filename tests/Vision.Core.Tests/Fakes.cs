using Vision.Core.Sources;
using Vision.Core.VirtualCam;

namespace Vision.Core.Tests;

/// <summary>Câmera virtual que só guarda o que recebe.</summary>
internal sealed class FakeVirtualCamera : IVirtualCamera
{
    private readonly Lock _lock = new();
    private byte[]? _last;

    public int FramesSent { get; private set; }
    public int NonBlackFrames { get; private set; }
    public bool Disposed { get; private set; }
    public bool IsConnected => true;

    public byte[]? LastFrame
    {
        get { lock (_lock) return _last; }
    }

    public void Send(byte[] bgrFrame)
    {
        var copy = (byte[])bgrFrame.Clone();
        lock (_lock)
        {
            _last = copy;
            FramesSent++;
            if (!TestImages.IsAllBlack(copy))
                NonBlackFrames++;
        }
    }

    public void Dispose() => Disposed = true;
}

/// <summary>Fonte local que gera quadros BGR24 numa thread própria até ser parada.</summary>
internal sealed class FakeVideoSource(int width = 640, int height = 480, bool failOnStart = false) : IVideoSource
{
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public event Action<VideoFrame>? FrameArrived;
    public event Action<string>? Failed;

    public bool Started { get; private set; }
    public bool Disposed { get; private set; }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (failOnStart)
            throw new InvalidOperationException("câmera ocupada");

        Started = true;
        using var image = TestImages.Split(width, height);
        var data = new byte[width * height * 3];
        System.Runtime.InteropServices.Marshal.Copy(image.Data, data, 0, data.Length);

        _loop = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                FrameArrived?.Invoke(new VideoFrame(data, width, height, PixelFormat.Bgr24));
                await Task.Delay(10);
            }
        });
        return Task.CompletedTask;
    }

    /// <summary>Simula a câmera sendo desconectada.</summary>
    public void SimulateFailure(string message)
    {
        _cts.Cancel();
        Failed?.Invoke(message);
    }

    public async ValueTask DisposeAsync()
    {
        Disposed = true;
        _cts.Cancel();
        if (_loop is not null)
            await _loop;
    }
}
