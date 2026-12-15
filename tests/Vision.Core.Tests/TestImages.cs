using OpenCvSharp;

namespace Vision.Core.Tests;

/// <summary>Imagens de teste geradas na hora, para não depender de arquivos binários no repositório.</summary>
internal static class TestImages
{
    public static readonly Scalar Red = new(0, 0, 255);
    public static readonly Scalar Blue = new(255, 0, 0);

    /// <summary>Imagem com a metade esquerda vermelha e a direita azul, codificada em JPEG.</summary>
    public static byte[] SplitJpeg(int width, int height)
    {
        using var image = Split(width, height);
        Cv2.ImEncode(".jpg", image, out var jpeg);
        return jpeg;
    }

    public static Mat Split(int width, int height)
    {
        var image = new Mat(height, width, MatType.CV_8UC3, Red);
        using (var right = new Mat(image, new Rect(width / 2, 0, width - width / 2, height)))
            right.SetTo(Blue);
        return image;
    }

    /// <summary>Lê o pixel (x, y) de um quadro BGR24 de 1280x720 como (B, G, R).</summary>
    public static (byte B, byte G, byte R) Pixel(byte[] frame, int x, int y)
    {
        int i = (y * Video.OutputFormat.Width + x) * 3;
        return (frame[i], frame[i + 1], frame[i + 2]);
    }

    public static bool IsRed(byte[] frame, int x, int y)
    {
        var (b, g, r) = Pixel(frame, x, y);
        return r > 200 && g < 60 && b < 60;
    }

    public static bool IsBlue(byte[] frame, int x, int y)
    {
        var (b, g, r) = Pixel(frame, x, y);
        return b > 200 && g < 60 && r < 60;
    }

    public static bool IsBlack(byte[] frame, int x, int y)
    {
        var (b, g, r) = Pixel(frame, x, y);
        return b < 10 && g < 10 && r < 10;
    }

    public static bool IsAllBlack(byte[] frame) => frame.AsSpan().IndexOfAnyExcept((byte)0) < 0;
}
