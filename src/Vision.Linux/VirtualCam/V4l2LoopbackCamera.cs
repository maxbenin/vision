using System.Runtime.InteropServices;

using Vision.Core.Video;

using static Vision.Linux.VirtualCam.V4l2Native;

namespace Vision.Linux.VirtualCam;

/// <summary>
/// Câmera virtual do Linux: escreve os quadros num dispositivo do v4l2loopback (por padrão
/// <c>/dev/video10</c>, carregado com <c>card_label="Vision"</c>) em YU12 1280x720 a 30 fps.
/// </summary>
public sealed unsafe class V4l2LoopbackCamera : PacedVirtualCamera
{
    public const string DefaultDevice = "/dev/video10";

    /// <summary>Comando sugerido quando o dispositivo não existe.</summary>
    public const string ModprobeCommand =
        "sudo modprobe v4l2loopback devices=1 video_nr=10 card_label=\"Vision\" exclusive_caps=1";

    private static readonly int FrameSize = I420.FrameSize(OutputFormat.Width, OutputFormat.Height);

    private readonly Lock _fdLock = new();
    private int _fd;
    private long _readersCheckedAt = long.MinValue / 2;
    private bool _hasReaders;

    /// <summary>Abre o dispositivo e define o formato de saída.</summary>
    /// <exception cref="VirtualCameraException">O dispositivo não existe, não é do v4l2loopback ou recusou o formato.</exception>
    public V4l2LoopbackCamera(string devicePath = DefaultDevice) : base(FrameSize)
    {
        if (!Environment.Is64BitProcess || !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("A câmera v4l2loopback exige Linux de 64 bits.");

        DevicePath = devicePath;
        _fd = OpenDevice(devicePath);
        try
        {
            CardName = QueryCapabilities(_fd, devicePath);
            SetFormat(_fd, devicePath);
        }
        catch
        {
            Close(_fd);
            _fd = -1;
            throw;
        }

        StartPacing();
    }

    /// <summary>Só para testes: escreve num descritor já aberto (um arquivo comum), sem negociar formato.</summary>
    internal V4l2LoopbackCamera(int fd, string label) : base(FrameSize)
    {
        _fd = fd;
        DevicePath = label;
        CardName = label;
        StartPacing();
    }

    public string DevicePath { get; }

    /// <summary>Se outro programa está com o dispositivo aberto (consultado no máximo a cada 2 segundos).</summary>
    public override bool IsConnected
    {
        get
        {
            var now = Environment.TickCount64;
            if (now - _readersCheckedAt >= 2000)
            {
                _readersCheckedAt = now;
                _hasReaders = DeviceReaders.IsOpenByAnotherProcess(DevicePath);
            }
            return _hasReaders;
        }
    }

    /// <summary>Nome que os apps mostram (o <c>card_label</c> do módulo, por exemplo "Vision").</summary>
    public string CardName { get; }

    /// <summary>Descrição curta do formato de saída.</summary>
    public static string FormatDescription =>
        $"YU12 {OutputFormat.Width}x{OutputFormat.Height} a {OutputFormat.FrameRate:0} fps";

    protected override void ConvertFrame(byte[] bgr, byte[] output) =>
        I420.FromBgr(bgr, OutputFormat.Width, OutputFormat.Height, output);

    protected override void WriteFrame(byte[] output)
    {
        lock (_fdLock)
        {
            if (_fd < 0) throw new ObjectDisposedException(nameof(V4l2LoopbackCamera));

            fixed (byte* p = output)
            {
                nuint done = 0;
                var total = (nuint)output.Length;
                while (done < total)
                {
                    var n = V4l2Native.Write(_fd, p + done, total - done);
                    if (n < 0)
                    {
                        var errno = Marshal.GetLastPInvokeError();
                        if (errno == EINTR) continue;
                        throw new IOException($"Falha ao escrever em {DevicePath}: {ErrorText(errno)}");
                    }
                    if (n == 0)
                        throw new IOException($"{DevicePath} não aceitou mais dados.");
                    done += (nuint)n;
                }
            }
        }
    }

    protected override void DisposeCore()
    {
        lock (_fdLock)
        {
            if (_fd >= 0)
                Close(_fd);
            _fd = -1;
        }
    }

    private static int OpenDevice(string path)
    {
        var fd = Open(path, O_RDWR | O_CLOEXEC);
        if (fd >= 0) return fd;

        var errno = Marshal.GetLastPInvokeError();
        throw errno switch
        {
            ENOENT => new VirtualCameraException(
                $"{path} não existe. O módulo v4l2loopback está carregado? Rode:\n  {ModprobeCommand}"),
            EACCES => new VirtualCameraException(
                $"Sem permissão para abrir {path}. Adicione seu usuário ao grupo video " +
                "(sudo usermod -aG video $USER) e entre de novo na sessão."),
            EBUSY => new VirtualCameraException($"{path} está ocupado por outro programa."),
            _ => new VirtualCameraException($"Não consegui abrir {path}: {ErrorText(errno)}"),
        };
    }

    private static string QueryCapabilities(int fd, string path)
    {
        V4l2Capability caps = default;
        if (Ioctl(fd, VIDIOC_QUERYCAP, &caps) < 0)
        {
            var errno = Marshal.GetLastPInvokeError();
            throw errno == ENOTTY
                ? new VirtualCameraException($"{path} não é um dispositivo de vídeo.")
                : new VirtualCameraException($"Falha ao consultar {path}: {ErrorText(errno)}");
        }

        if ((caps.EffectiveCaps & V4L2_CAP_VIDEO_OUTPUT) == 0)
        {
            throw new VirtualCameraException(
                $"{path} ({caps.CardName}, driver {caps.DriverName}) não aceita escrita de vídeo. " +
                "Confira se é o dispositivo do v4l2loopback (v4l2-ctl --list-devices) e se outro programa já não está escrevendo nele.");
        }

        return caps.CardName;
    }

    private static void SetFormat(int fd, string path)
    {
        var format = new V4l2Format
        {
            Type = V4L2_BUF_TYPE_VIDEO_OUTPUT,
            Pix = new V4l2PixFormat
            {
                Width = OutputFormat.Width,
                Height = OutputFormat.Height,
                PixelFormat = V4L2_PIX_FMT_YUV420,
                Field = V4L2_FIELD_NONE,
                BytesPerLine = OutputFormat.Width,
                SizeImage = (uint)FrameSize,
                Colorspace = V4L2_COLORSPACE_SRGB,
            },
        };

        if (Ioctl(fd, VIDIOC_S_FMT, &format) < 0)
        {
            var errno = Marshal.GetLastPInvokeError();
            throw new VirtualCameraException(
                errno == EBUSY
                    ? $"{path} está em uso com outro formato (outro programa escrevendo ou lendo). Feche-o e tente de novo."
                    : $"{path} recusou o formato {FormatDescription}: {ErrorText(errno)}");
        }

        if (format.Pix.Width != OutputFormat.Width || format.Pix.Height != OutputFormat.Height
            || format.Pix.PixelFormat != V4L2_PIX_FMT_YUV420 || format.Pix.SizeImage < FrameSize)
        {
            throw new VirtualCameraException(
                $"{path} trocou o formato pedido por {format.Pix.Width}x{format.Pix.Height} " +
                $"(fourcc 0x{format.Pix.PixelFormat:X8}, {format.Pix.SizeImage} bytes). " +
                "Recarregue o v4l2loopback sem opções de formato fixo.");
        }
    }
}

/// <summary>A câmera virtual não pôde ser aberta. A mensagem já diz o que fazer.</summary>
public sealed class VirtualCameraException(string message) : Exception(message);
