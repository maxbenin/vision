using OpenCvSharp;

namespace Vision.Linux.Sources;

/// <summary>Leitor de quadros por trás da <see cref="LinuxCamera"/>. Existe para os testes trocarem a webcam por outra coisa.</summary>
internal interface IFrameCapture : IDisposable
{
    /// <summary>Lê o próximo quadro em BGR24. <c>false</c> quando não veio quadro (erro, fim ou câmera desligada).</summary>
    bool Read(Mat frame);

    /// <summary>O modo que o dispositivo aceitou, para mostrar ao usuário.</summary>
    string Description { get; }
}

/// <summary>Leitor com o <see cref="VideoCapture"/> do OpenCV (backend V4L2 para webcams).</summary>
internal sealed class OpenCvFrameCapture : IFrameCapture
{
    /// <summary>CAP_PROP_READ_TIMEOUT_MSEC (OpenCV 4.x): quanto um <c>read</c> espera antes de desistir.</summary>
    private const VideoCaptureProperties ReadTimeoutMsec = (VideoCaptureProperties)69;

    private readonly VideoCapture _capture;

    private OpenCvFrameCapture(VideoCapture capture, string description)
    {
        _capture = capture;
        Description = description;
    }

    public string Description { get; }

    /// <summary>
    /// Abre uma webcam pelo V4L2 pedindo o modo escolhido (ou MJPG 1280x720 a 30 fps).
    /// Devolve nulo se o OpenCV não conseguir abrir.
    /// </summary>
    public static OpenCvFrameCapture? OpenV4l2(string devicePath, CaptureMode? mode)
    {
        var requested = mode ?? new CaptureMode(CaptureMode.Mjpg, CaptureModePicker.PreferredWidth, CaptureModePicker.PreferredHeight, 30);
        var capture = new VideoCapture();
        try
        {
            if (!capture.Open(devicePath, VideoCaptureAPIs.V4L2) || !capture.IsOpened())
            {
                capture.Dispose();
                return null;
            }

            // No V4L2 a ordem importa: formato, depois tamanho, depois fps.
            capture.Set(VideoCaptureProperties.FourCC, requested.PixelFormat);
            capture.Set(VideoCaptureProperties.FrameWidth, requested.Width);
            capture.Set(VideoCaptureProperties.FrameHeight, requested.Height);
            capture.Set(VideoCaptureProperties.Fps, requested.Fps);
            capture.Set(ReadTimeoutMsec, 2000);

            var fourcc = (uint)capture.Get(VideoCaptureProperties.FourCC);
            var actual = new CaptureMode(
                fourcc,
                (int)capture.Get(VideoCaptureProperties.FrameWidth),
                (int)capture.Get(VideoCaptureProperties.FrameHeight),
                capture.Get(VideoCaptureProperties.Fps));
            return new OpenCvFrameCapture(capture, actual.ToString());
        }
        catch
        {
            capture.Dispose();
            throw;
        }
    }

    /// <summary>Abre um arquivo de vídeo (testes).</summary>
    public static OpenCvFrameCapture? OpenFile(string path)
    {
        var capture = new VideoCapture(path);
        if (capture.IsOpened())
            return new OpenCvFrameCapture(capture, Path.GetFileName(path));

        capture.Dispose();
        return null;
    }

    public bool Read(Mat frame) => _capture.Read(frame) && !frame.Empty();

    public void Dispose() => _capture.Dispose();
}
