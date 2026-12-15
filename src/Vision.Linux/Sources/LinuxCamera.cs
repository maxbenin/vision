using System.Diagnostics;

using OpenCvSharp;

using Vision.Core.Localization;
using Vision.Core.Sources;
using Vision.Linux.VirtualCam;

namespace Vision.Linux.Sources;

/// <summary>
/// Webcam do computador no Linux: lê pelo V4L2 com o OpenCV numa thread própria e entrega quadros BGR24.
/// Escolhe o modo como o app do Windows (perto de 1280x720, pelo menos 25 fps, MJPG antes de YUYV).
/// </summary>
public sealed class LinuxCamera : IVideoSource
{
    /// <summary>Sem quadro por este tempo, a câmera é dada como parada.</summary>
    internal TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(3);

    private readonly string _id;
    private readonly Func<string, IFrameCapture?>? _opener;
    private readonly Func<string, bool> _exists;
    private readonly CancellationTokenSource _stop = new();
    private IFrameCapture? _capture;
    private Thread? _thread;
    private Mat? _firstFrame;
    private byte[] _buffer = [];
    private int _disposed;

    /// <param name="id">O <see cref="V4l2CameraInfo.Id"/> (link do by-id ou <c>/dev/videoN</c>).</param>
    public LinuxCamera(string id) : this(id, null, null)
    {
    }

    /// <summary>Para testes: <paramref name="opener"/> substitui o OpenCV e <paramref name="exists"/> o teste do nó.</summary>
    internal LinuxCamera(string id, Func<string, IFrameCapture?>? opener, Func<string, bool>? exists)
    {
        _id = id;
        _opener = opener;
        _exists = exists ?? File.Exists;
    }

    public event Action<VideoFrame>? FrameArrived;

    public event Action<string>? Failed;

    /// <summary>Nó atual da webcam (definido em <see cref="StartAsync"/>).</summary>
    public string? DevicePath { get; private set; }

    /// <summary>Modo que a webcam aceitou, por exemplo "MJPG 1280x720 a 30 fps".</summary>
    public string? Mode { get; private set; }

    public Task StartAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Start(cancellationToken), cancellationToken);

    private void Start(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_capture is not null) throw new InvalidOperationException("LinuxCamera already started.");

        var device = V4l2CameraFinder.ResolveDevicePath(_id);
        DevicePath = device;

        var capture = _opener is not null ? _opener(device) : OpenReal(device);
        if (capture is null)
            throw new InvalidOperationException(DescribeOpenFailure(device));

        // O primeiro quadro confirma que a transmissão começou: é aqui que o kernel recusa
        // quando outro programa já está com a câmera.
        var first = new Mat();
        var deadline = Stopwatch.StartNew();
        while (!capture.Read(first))
        {
            if (cancellationToken.IsCancellationRequested || deadline.Elapsed > StallTimeout || !_exists(device))
            {
                first.Dispose();
                capture.Dispose();
                cancellationToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException(DescribeOpenFailure(device));
            }
            Thread.Sleep(20);
        }

        _capture = capture;
        _firstFrame = first;
        Mode = capture.Description;
        _thread = new Thread(ReadLoop) { IsBackground = true, Name = $"LinuxCamera {device}" };
        _thread.Start();
    }

    private IFrameCapture? OpenReal(string device)
    {
        var error = V4l2Device.OpenError(device);
        if (error != 0)
            throw new InvalidOperationException(DescribeErrno(error, device));

        var mode = CaptureModePicker.Pick(V4l2Device.EnumerateModes(device));
        return OpenCvFrameCapture.OpenV4l2(device, mode);
    }

    private string DescribeOpenFailure(string device)
    {
        if (!_exists(device)) return Loc.T("Camera.Unavailable");
        if (_opener is null && V4l2Device.IsBusy(device)) return Loc.T("Camera.InUse");
        return Loc.T("Camera.OpenFailed");
    }

    private static string DescribeErrno(int errno, string device) => errno switch
    {
        V4l2Native.ENOENT or V4l2Native.ENODEV => Loc.T("Camera.Unavailable"),
        V4l2Native.EACCES => Loc.T("Camera.AccessDenied"),
        V4l2Native.EBUSY => Loc.T("Camera.InUse"),
        _ => $"{device}: {V4l2Native.ErrorText(errno)}",
    };

    private void ReadLoop()
    {
        var capture = _capture!;
        var frame = _firstFrame!;
        var token = _stop.Token;
        var lastFrame = Stopwatch.StartNew();
        var haveFrame = true;

        try
        {
            while (!token.IsCancellationRequested)
            {
                if (haveFrame)
                {
                    Deliver(frame);
                    lastFrame.Restart();
                }
                else
                {
                    var device = DevicePath!;
                    if (!_exists(device))
                    {
                        Fail(Loc.T("Camera.Disconnected"));
                        return;
                    }
                    if (lastFrame.Elapsed > StallTimeout)
                    {
                        Fail(_opener is null && V4l2Device.IsBusy(device) ? Loc.T("Camera.InUse") : Loc.T("Camera.Unavailable"));
                        return;
                    }
                    Thread.Sleep(20);
                }

                if (token.IsCancellationRequested) break;
                haveFrame = capture.Read(frame);
            }
        }
        catch (Exception ex) when (ex is OpenCVException or InvalidOperationException)
        {
            if (!token.IsCancellationRequested)
                Fail(ex.Message);
        }
    }

    private void Deliver(Mat frame)
    {
        if (frame.Type() != MatType.CV_8UC3) return;

        int width = frame.Width;
        int height = frame.Height;
        int size = width * height * 3;
        if (_buffer.Length != size)
            _buffer = new byte[size];

        if (frame.IsContinuous())
        {
            System.Runtime.InteropServices.Marshal.Copy(frame.Data, _buffer, 0, size);
        }
        else
        {
            using var copy = frame.Clone();
            System.Runtime.InteropServices.Marshal.Copy(copy.Data, _buffer, 0, size);
        }

        FrameArrived?.Invoke(new VideoFrame(_buffer, width, height, PixelFormat.Bgr24));
    }

    private void Fail(string message)
    {
        if (!_stop.IsCancellationRequested)
            Failed?.Invoke(message);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        _stop.Cancel();
        if (_thread is { } thread && thread != Thread.CurrentThread)
            await Task.Run(() => thread.Join(TimeSpan.FromSeconds(3))).ConfigureAwait(false);

        _capture?.Dispose();
        _capture = null;
        _firstFrame?.Dispose();
        _firstFrame = null;
        _stop.Dispose();
    }
}
