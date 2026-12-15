using System.Runtime.InteropServices;

namespace Vision.Linux.VirtualCam;

/// <summary>
/// Chamadas da libc e estruturas do V4L2 (linux/videodev2.h) usadas para escrever no v4l2loopback
/// e para listar e conferir as webcams (fase 3).
/// Os tamanhos e offsets valem para Linux de 64 bits (x86_64 e arm64); há testes que os conferem.
/// </summary>
internal static unsafe partial class V4l2Native
{
    public const int O_RDONLY = 0x0;
    public const int O_RDWR = 0x2;
    public const int O_NONBLOCK = 0x800;
    public const int O_CLOEXEC = 0x80000;

    public const int EINTR = 4;
    public const int ENOENT = 2;
    public const int EACCES = 13;
    public const int EBUSY = 16;
    public const int ENOTTY = 25;

    public const int ENODEV = 19;
    public const int EINVAL = 22;

    public const uint V4L2_BUF_TYPE_VIDEO_CAPTURE = 1;
    public const uint V4L2_BUF_TYPE_VIDEO_OUTPUT = 2;
    public const uint V4L2_FIELD_NONE = 1;
    public const uint V4L2_COLORSPACE_SRGB = 8;
    public const uint V4L2_CAP_VIDEO_CAPTURE = 0x00000001;
    public const uint V4L2_CAP_VIDEO_OUTPUT = 0x00000002;
    public const uint V4L2_CAP_VIDEO_CAPTURE_MPLANE = 0x00001000;
    public const uint V4L2_CAP_DEVICE_CAPS = 0x80000000;

    /// <summary>'YU12': planar YUV 4:2:0, plano Y, depois U, depois V (I420).</summary>
    public static readonly uint V4L2_PIX_FMT_YUV420 = FourCc('Y', 'U', '1', '2');

    public const uint V4L2_FRMSIZE_TYPE_DISCRETE = 1;
    public const uint V4L2_FRMIVAL_TYPE_DISCRETE = 1;

    public static readonly nuint VIDIOC_QUERYCAP = Ior('V', 0, (uint)sizeof(V4l2Capability));
    public static readonly nuint VIDIOC_G_FMT = Iowr('V', 4, (uint)sizeof(V4l2Format));
    public static readonly nuint VIDIOC_S_FMT = Iowr('V', 5, (uint)sizeof(V4l2Format));
    public static readonly nuint VIDIOC_ENUM_FMT = Iowr('V', 2, (uint)sizeof(V4l2FmtDesc));
    public static readonly nuint VIDIOC_ENUM_FRAMESIZES = Iowr('V', 74, (uint)sizeof(V4l2FrmSizeEnum));
    public static readonly nuint VIDIOC_ENUM_FRAMEINTERVALS = Iowr('V', 75, (uint)sizeof(V4l2FrmIvalEnum));

    public static uint FourCc(char a, char b, char c, char d) =>
        (uint)a | ((uint)b << 8) | ((uint)c << 16) | ((uint)d << 24);

    // Macros _IOR e _IOWR do Linux (asm-generic/ioctl.h): direção nos bits 30-31, tamanho nos 16-29.
    private const uint IocWrite = 1;
    private const uint IocRead = 2;

    private static nuint Ioc(uint dir, char type, uint nr, uint size) =>
        (nuint)((dir << 30) | (size << 16) | ((uint)type << 8) | nr);

    private static nuint Ior(char type, uint nr, uint size) => Ioc(IocRead, type, nr, size);

    private static nuint Iowr(char type, uint nr, uint size) => Ioc(IocRead | IocWrite, type, nr, size);

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    public static partial int Ioctl(int fd, nuint request, void* arg);

    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    public static partial nint Write(int fd, byte* buffer, nuint count);

    [LibraryImport("libc", EntryPoint = "close", SetLastError = true)]
    public static partial int Close(int fd);

    public static string ErrorText(int errno) => Marshal.GetPInvokeErrorMessage(errno);
}

/// <summary>struct v4l2_pix_format (48 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct V4l2PixFormat
{
    public uint Width;
    public uint Height;
    public uint PixelFormat;
    public uint Field;
    public uint BytesPerLine;
    public uint SizeImage;
    public uint Colorspace;
    public uint Priv;
    public uint Flags;
    public uint YcbcrEnc;
    public uint Quantization;
    public uint XferFunc;
}

/// <summary>
/// struct v4l2_format: o tipo e uma união de 200 bytes. A união tem ponteiros (v4l2_window),
/// então no Linux de 64 bits ela começa no byte 8 e a estrutura tem 208 bytes.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 208)]
internal struct V4l2Format
{
    [FieldOffset(0)] public uint Type;
    [FieldOffset(8)] public V4l2PixFormat Pix;
}

/// <summary>struct v4l2_capability (104 bytes).</summary>
[StructLayout(LayoutKind.Explicit, Size = 104)]
internal unsafe struct V4l2Capability
{
    [FieldOffset(0)] public fixed byte Driver[16];
    [FieldOffset(16)] public fixed byte Card[32];
    [FieldOffset(48)] public fixed byte BusInfo[32];
    [FieldOffset(80)] public uint Version;
    [FieldOffset(84)] public uint Capabilities;
    [FieldOffset(88)] public uint DeviceCaps;

    public readonly string CardName
    {
        get
        {
            fixed (byte* p = Card)
                return Marshal.PtrToStringUTF8((nint)p, Length(p, 32));
        }
    }

    public readonly string DriverName
    {
        get
        {
            fixed (byte* p = Driver)
                return Marshal.PtrToStringUTF8((nint)p, Length(p, 16));
        }
    }

    /// <summary>Recursos deste nó (device_caps quando o driver informa; senão, os do dispositivo todo).</summary>
    public readonly uint EffectiveCaps =>
        (Capabilities & V4l2Native.V4L2_CAP_DEVICE_CAPS) != 0 ? DeviceCaps : Capabilities;

    private static int Length(byte* p, int max)
    {
        int n = 0;
        while (n < max && p[n] != 0) n++;
        return n;
    }
}

/// <summary>struct v4l2_fmtdesc (64 bytes): um formato de pixel que o dispositivo oferece.</summary>
[StructLayout(LayoutKind.Explicit, Size = 64)]
internal struct V4l2FmtDesc
{
    [FieldOffset(0)] public uint Index;
    [FieldOffset(4)] public uint Type;
    [FieldOffset(8)] public uint Flags;
    [FieldOffset(44)] public uint PixelFormat;
}

/// <summary>
/// struct v4l2_frmsizeenum (44 bytes). No tipo discreto (o das webcams USB/UVC) vale
/// <see cref="Width"/> x <see cref="Height"/>; nos tipos contínuo e em degraus, a união guarda
/// mínimos, máximos e passos, que se sobrepõem aos dois primeiros campos.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 44)]
internal struct V4l2FrmSizeEnum
{
    [FieldOffset(0)] public uint Index;
    [FieldOffset(4)] public uint PixelFormat;
    [FieldOffset(8)] public uint Type;

    // discrete
    [FieldOffset(12)] public uint Width;
    [FieldOffset(16)] public uint Height;

    // stepwise / continuous
    [FieldOffset(12)] public uint MinWidth;
    [FieldOffset(16)] public uint MaxWidth;
    [FieldOffset(20)] public uint StepWidth;
    [FieldOffset(24)] public uint MinHeight;
    [FieldOffset(28)] public uint MaxHeight;
    [FieldOffset(32)] public uint StepHeight;
}

/// <summary>struct v4l2_frmivalenum (52 bytes). O intervalo é o tempo por quadro: fps = denominador / numerador.</summary>
[StructLayout(LayoutKind.Explicit, Size = 52)]
internal struct V4l2FrmIvalEnum
{
    [FieldOffset(0)] public uint Index;
    [FieldOffset(4)] public uint PixelFormat;
    [FieldOffset(8)] public uint Width;
    [FieldOffset(12)] public uint Height;
    [FieldOffset(16)] public uint Type;
    [FieldOffset(20)] public uint Numerator;   // discrete.numerator ou stepwise.min.numerator
    [FieldOffset(24)] public uint Denominator; // discrete.denominator ou stepwise.min.denominator
}
