using System.Runtime.InteropServices;

using Vision.Linux.VirtualCam;

using static Vision.Linux.VirtualCam.V4l2Native;

namespace Vision.Linux.Sources;

/// <summary>O que o <c>VIDIOC_QUERYCAP</c> diz de um nó <c>/dev/videoN</c>.</summary>
public readonly record struct V4l2DeviceCaps(string Card, string Driver, uint DeviceCaps)
{
    /// <summary>Driver do v4l2loopback (a câmera virtual), que nunca deve aparecer como fonte.</summary>
    public const string LoopbackDriver = "v4l2 loopback";

    public bool IsLoopback => Driver == LoopbackDriver;

    /// <summary>Nó que captura vídeo num plano só (o que o OpenCV lê). Nós de metadados das webcams UVC ficam de fora.</summary>
    public bool CanCapture => (DeviceCaps & V4L2_CAP_VIDEO_CAPTURE) != 0;
}

/// <summary>Consultas diretas ao V4L2 por ioctl: recursos, modos oferecidos e se a câmera está ocupada.</summary>
internal static unsafe class V4l2Device
{
    /// <summary>Abre e fecha o nó, devolvendo o errno (0 = abriu).</summary>
    public static int OpenError(string path)
    {
        int fd = Open(path, O_RDWR | O_NONBLOCK | O_CLOEXEC);
        if (fd < 0) return Marshal.GetLastPInvokeError();
        Close(fd);
        return 0;
    }

    public static V4l2DeviceCaps? TryQueryCaps(string path)
    {
        int fd = Open(path, O_RDWR | O_NONBLOCK | O_CLOEXEC);
        if (fd < 0) return null;
        try
        {
            V4l2Capability cap;
            if (IoctlRetry(fd, VIDIOC_QUERYCAP, &cap) < 0) return null;
            return new V4l2DeviceCaps(cap.CardName, cap.DriverName, cap.EffectiveCaps);
        }
        finally
        {
            Close(fd);
        }
    }

    /// <summary>
    /// Todos os modos de captura que o dispositivo anuncia. Para tamanhos contínuos ou em degraus,
    /// oferece 1280x720 e 640x480 quando cabem. Devolve lista vazia se o dispositivo não responder.
    /// </summary>
    public static IReadOnlyList<CaptureMode> EnumerateModes(string path)
    {
        var modes = new List<CaptureMode>();
        int fd = Open(path, O_RDWR | O_NONBLOCK | O_CLOEXEC);
        if (fd < 0) return modes;
        try
        {
            for (uint f = 0; f < 64; f++)
            {
                var desc = new V4l2FmtDesc { Index = f, Type = V4L2_BUF_TYPE_VIDEO_CAPTURE };
                if (IoctlRetry(fd, VIDIOC_ENUM_FMT, &desc) < 0) break;

                foreach (var (w, h) in FrameSizes(fd, desc.PixelFormat))
                    modes.Add(new CaptureMode(desc.PixelFormat, (int)w, (int)h, MaxFps(fd, desc.PixelFormat, w, h)));
            }
        }
        finally
        {
            Close(fd);
        }
        return modes;
    }

    /// <summary>
    /// Se outro programa está capturando: o kernel recusa trocar o formato (<c>EBUSY</c>) enquanto
    /// alguém tem a transmissão aberta. Reaplica o formato atual, sem mudar nada.
    /// </summary>
    public static bool IsBusy(string path)
    {
        int fd = Open(path, O_RDWR | O_NONBLOCK | O_CLOEXEC);
        if (fd < 0) return Marshal.GetLastPInvokeError() == EBUSY;
        try
        {
            var fmt = new V4l2Format { Type = V4L2_BUF_TYPE_VIDEO_CAPTURE };
            if (IoctlRetry(fd, VIDIOC_G_FMT, &fmt) < 0) return false;
            if (IoctlRetry(fd, VIDIOC_S_FMT, &fmt) == 0) return false;
            return Marshal.GetLastPInvokeError() == EBUSY;
        }
        finally
        {
            Close(fd);
        }
    }

    private static List<(uint W, uint H)> FrameSizes(int fd, uint pixelFormat)
    {
        var sizes = new List<(uint, uint)>();
        for (uint i = 0; i < 256; i++)
        {
            var size = new V4l2FrmSizeEnum { Index = i, PixelFormat = pixelFormat };
            if (IoctlRetry(fd, VIDIOC_ENUM_FRAMESIZES, &size) < 0) break;

            if (size.Type == V4L2_FRMSIZE_TYPE_DISCRETE)
            {
                sizes.Add((size.Width, size.Height));
                continue;
            }

            // Contínuo ou em degraus: um único item com limites.
            foreach (var (w, h) in new (uint, uint)[] { (1280, 720), (640, 480) })
            {
                if (w >= size.MinWidth && w <= size.MaxWidth && h >= size.MinHeight && h <= size.MaxHeight)
                    sizes.Add((w, h));
            }
            break;
        }
        return sizes;
    }

    private static double MaxFps(int fd, uint pixelFormat, uint width, uint height)
    {
        double best = 0;
        for (uint i = 0; i < 64; i++)
        {
            var ival = new V4l2FrmIvalEnum { Index = i, PixelFormat = pixelFormat, Width = width, Height = height };
            if (IoctlRetry(fd, VIDIOC_ENUM_FRAMEINTERVALS, &ival) < 0) break;

            // No caso em degraus, Numerator/Denominator são o intervalo mínimo, ou seja, o máximo de fps.
            if (ival.Numerator > 0)
                best = Math.Max(best, (double)ival.Denominator / ival.Numerator);

            if (ival.Type != V4L2_FRMIVAL_TYPE_DISCRETE) break;
        }

        // Driver que não informa intervalos: supõe 30 fps, o comum das webcams.
        return best > 0 ? best : 30;
    }

    private static int IoctlRetry(int fd, nuint request, void* arg)
    {
        int r;
        do
        {
            r = Ioctl(fd, request, arg);
        }
        while (r < 0 && Marshal.GetLastPInvokeError() == EINTR);
        return r;
    }
}
