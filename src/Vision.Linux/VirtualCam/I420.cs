using OpenCvSharp;

namespace Vision.Linux.VirtualCam;

/// <summary>Conversão de BGR24 para I420 (YU12), o formato que o Chrome, o Firefox e o OBS leem do v4l2loopback.</summary>
internal static class I420
{
    public static int FrameSize(int width, int height) => width * height * 3 / 2;

    /// <summary>Converte <paramref name="bgr"/> (width x height x 3) para <paramref name="i420"/> sem alocar.</summary>
    public static void FromBgr(byte[] bgr, int width, int height, byte[] i420)
    {
        if (bgr.Length < width * height * 3)
            throw new ArgumentException("Quadro BGR menor que o esperado.", nameof(bgr));
        if (i420.Length < FrameSize(width, height))
            throw new ArgumentException("Buffer I420 menor que o esperado.", nameof(i420));

        using var src = Mat.FromPixelData(height, width, MatType.CV_8UC3, bgr);
        using var dst = Mat.FromPixelData(height * 3 / 2, width, MatType.CV_8UC1, i420);
        Cv2.CvtColor(src, dst, ColorConversionCodes.BGR2YUV_I420);
    }
}
