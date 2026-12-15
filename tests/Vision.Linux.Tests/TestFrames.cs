using OpenCvSharp;

using Vision.Core.Video;

namespace Vision.Linux.Tests;

internal static class TestFrames
{
    public static readonly int I420Size = OutputFormat.Width * OutputFormat.Height * 3 / 2;

    /// <summary>Quadro de saída 1280x720 BGR24 de uma cor só.</summary>
    public static byte[] Solid(byte b, byte g, byte r)
    {
        var frame = new byte[OutputFormat.BufferSize];
        for (int i = 0; i < frame.Length; i += 3)
        {
            frame[i] = b;
            frame[i + 1] = g;
            frame[i + 2] = r;
        }
        return frame;
    }

    public static byte[] RedJpeg(int width = 640, int height = 480)
    {
        using var image = new Mat(height, width, MatType.CV_8UC3, new Scalar(0, 0, 255));
        Cv2.ImEncode(".jpg", image, out var jpeg);
        return jpeg;
    }

    /// <summary>Valores Y, U e V no centro de um quadro I420 de 1280x720.</summary>
    public static (int Y, int U, int V) CenterYuv(ReadOnlySpan<byte> i420)
    {
        const int w = OutputFormat.Width, h = OutputFormat.Height;
        int y = i420[(h / 2) * w + w / 2];
        int u = i420[w * h + (h / 4) * (w / 2) + w / 4];
        int v = i420[w * h + w * h / 4 + (h / 4) * (w / 2) + w / 4];
        return (y, u, v);
    }

    public static async Task WaitUntil(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Condição não atingida a tempo.");
            await Task.Delay(20);
        }
    }
}
