using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Vision.Linux.VirtualCam;

namespace Vision.Linux.Tests;

/// <summary>
/// Confere as estruturas e os números de ioctl contra os valores do linux/videodev2.h em 64 bits.
/// Um erro aqui faria o kernel ler o formato errado sem nenhum aviso.
/// </summary>
public class V4l2NativeTests
{
    [Fact]
    public void Structs_HaveKernelSizesAndOffsets()
    {
        Assert.Equal(48, Unsafe.SizeOf<V4l2PixFormat>());
        Assert.Equal(208, Unsafe.SizeOf<V4l2Format>());
        Assert.Equal(104, Unsafe.SizeOf<V4l2Capability>());
        Assert.Equal(8, (int)Marshal.OffsetOf<V4l2Format>(nameof(V4l2Format.Pix)));
        Assert.Equal(20, (int)Marshal.OffsetOf<V4l2PixFormat>(nameof(V4l2PixFormat.SizeImage)));
    }

    [Fact]
    public void CaptureStructs_HaveKernelSizesAndOffsets()
    {
        // Valores impressos por um programa em C com linux/videodev2.h (Ubuntu 24.04, x86_64).
        Assert.Equal(64, Unsafe.SizeOf<V4l2FmtDesc>());
        Assert.Equal(44, (int)Marshal.OffsetOf<V4l2FmtDesc>(nameof(V4l2FmtDesc.PixelFormat)));
        Assert.Equal(44, Unsafe.SizeOf<V4l2FrmSizeEnum>());
        Assert.Equal(12, (int)Marshal.OffsetOf<V4l2FrmSizeEnum>(nameof(V4l2FrmSizeEnum.Width)));
        Assert.Equal(28, (int)Marshal.OffsetOf<V4l2FrmSizeEnum>(nameof(V4l2FrmSizeEnum.MaxHeight)));
        Assert.Equal(52, Unsafe.SizeOf<V4l2FrmIvalEnum>());
        Assert.Equal(20, (int)Marshal.OffsetOf<V4l2FrmIvalEnum>(nameof(V4l2FrmIvalEnum.Numerator)));
    }

    [Fact]
    public void CaptureIoctlNumbers_MatchVideodev2()
    {
        Assert.Equal((nuint)0xC0405602, V4l2Native.VIDIOC_ENUM_FMT);
        Assert.Equal((nuint)0xC02C564A, V4l2Native.VIDIOC_ENUM_FRAMESIZES);
        Assert.Equal((nuint)0xC034564B, V4l2Native.VIDIOC_ENUM_FRAMEINTERVALS);
    }

    [Fact]
    public void IoctlNumbers_MatchVideodev2()
    {
        Assert.Equal((nuint)0x80685600, V4l2Native.VIDIOC_QUERYCAP);
        Assert.Equal((nuint)0xC0D05604, V4l2Native.VIDIOC_G_FMT);
        Assert.Equal((nuint)0xC0D05605, V4l2Native.VIDIOC_S_FMT);
    }

    [Fact]
    public void Yu12FourCc_MatchesVideodev2()
    {
        Assert.Equal(0x32315559u, V4l2Native.V4L2_PIX_FMT_YUV420);
        Assert.Equal(0x47504A4Du, Vision.Linux.Sources.CaptureMode.Mjpg);
        Assert.Equal(0x56595559u, Vision.Linux.Sources.CaptureMode.Yuyv);
    }
}
