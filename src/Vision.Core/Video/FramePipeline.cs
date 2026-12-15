using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

using Microsoft.ML.OnnxRuntime;

using OpenCvSharp;

using Vision.Core.Effects.Teleport;
using Vision.Core.Localization;
using Vision.Core.Sources;

namespace Vision.Core.Video;

public sealed class FramePipeline : IDisposable
{
    private readonly Lock _stageLock = new();
    private readonly FrameComposer _composer = new(); 
    public TeleportEffect Teleport { get; } = new(TeleportStyleCatalog.CreateAll());
    private BackgroundCompositor? _compositor;
    private readonly byte[] _output = new byte[OutputFormat.BufferSize];
    private readonly Mat _raw = new();
    private int _busy;
    private int _userRotation;
    private volatile bool _mirror;
    public double ProcessingMs { get; private set; }
    public double MattingMs => _compositor?.MattingMs ?? 0;
    public event Action<byte[]>? FrameReady;

    public event Action<string>? StageFailed;

    public void RotateClockwise() => Interlocked.Exchange(ref _userRotation, (_userRotation + 90) % 360);

    public void RotateCounterClockwise() => Interlocked.Exchange(ref _userRotation, (_userRotation + 270) % 360);

    public void ToggleMirror() => _mirror = !_mirror;

    public void SetMirror(bool mirror) => _mirror = mirror;

    public void ResetRotation() => Interlocked.Exchange(ref _userRotation, 0);

    public void Submit(byte[] jpeg, int deviceRotation)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;

        Process(deviceRotation, (rotation, mirror) => _composer.Compose(jpeg, rotation, mirror, _output));
    }

    public void SubmitRaw(byte[] bgra, int width, int height) =>
        Submit(new VideoFrame(bgra, width, height, PixelFormat.Bgra32));

    /// <summary>
    /// Envia um quadro bruto de uma fonte local. O quadro é copiado antes de voltar,
    /// então a fonte pode reaproveitar o buffer. Se o pipeline estiver ocupado, o quadro é descartado.
    /// </summary>
    public void Submit(VideoFrame frame)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;

        try
        {
            var type = frame.Format == PixelFormat.Bgra32 ? MatType.CV_8UC4 : MatType.CV_8UC3;
            using var source = Mat.FromPixelData(frame.Height, frame.Width, type, frame.Data);
            if (frame.Format == PixelFormat.Bgra32)
                Cv2.CvtColor(source, _raw, ColorConversionCodes.BGRA2BGR);
            else
                source.CopyTo(_raw);
        }
        catch
        {
            Interlocked.Exchange(ref _busy, 0);
            throw;
        }

        Process(0, (rotation, mirror) => _composer.Compose(_raw, rotation, mirror, _output));
    }

    private void Process(int deviceRotation, Func<int, bool, bool> compose)
    {
        _ = Task.Run(() =>
        {
            try
            {
                var started = Stopwatch.GetTimestamp();
                var rotation = (deviceRotation + Volatile.Read(ref _userRotation)) % 360;

                if (compose(rotation, _mirror))
                {
                    ApplyBackground();
                    ProcessingMs = ProcessingMs * 0.9 + Stopwatch.GetElapsedTime(started).TotalMilliseconds * 0.1;
                    FrameReady?.Invoke(_output);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        });
    }
    private void ApplyBackground()
    {
        lock (_stageLock)
        {
            if (_compositor is null) return;
            try
            {
                _compositor.Apply(_output, Teleport);
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or OpenCVException)
            {
                _compositor = null;
                StageFailed?.Invoke(Loc.T("Pipeline.BackgroundFailed", ex.Message));
            }
        }
    }
    public void SetBackgroundCompositor(BackgroundCompositor? compositor)
    {
        lock (_stageLock)
        {
            _compositor = compositor;
            if (compositor is null)
                Teleport.Reset();
        }
    }
    public void Dispose()
    {
        _composer.Dispose();
        _raw.Dispose();
        Teleport.Dispose();
    }
}