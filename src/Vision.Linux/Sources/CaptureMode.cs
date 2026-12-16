using System.Globalization;

namespace Vision.Linux.Sources;

/// <summary>Um modo que a webcam oferece: formato de pixel (FourCC do V4L2), tamanho e quadros por segundo.</summary>
public readonly record struct CaptureMode(uint PixelFormat, int Width, int Height, double Fps)
{
    public static readonly uint Mjpg = FourCc('M', 'J', 'P', 'G');
    public static readonly uint Yuyv = FourCc('Y', 'U', 'Y', 'V');

    public string FourCcText => FourCcToText(PixelFormat);

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{FourCcText} {Width}x{Height} a {Fps:0.#} fps");

    public static uint FourCc(char a, char b, char c, char d) =>
        (uint)a | ((uint)b << 8) | ((uint)c << 16) | ((uint)d << 24);

    public static string FourCcToText(uint fourcc) => new(
    [
        (char)(fourcc & 0xFF),
        (char)((fourcc >> 8) & 0xFF),
        (char)((fourcc >> 16) & 0xFF),
        (char)((fourcc >> 24) & 0xFF),
    ]);
}

/// <summary>
/// Escolhe o modo da webcam com a mesma regra do app do Windows: até 1920 de largura e pelo menos
/// 25 fps, o mais perto de 1280x720, depois o de mais quadros por segundo. Entre modos iguais, MJPG
/// vem antes de YUYV, porque cabe na banda do USB 2.0 em 720p. Só entram formatos que o OpenCV converte.
/// </summary>
public static class CaptureModePicker
{
    public const int PreferredWidth = 1280;
    public const int PreferredHeight = 720;
    public const int MaxWidth = 1920;
    public const double MinFps = 25;

    public static CaptureMode? Pick(IEnumerable<CaptureMode> modes)
    {
        var usable = modes.Where(m => m.PixelFormat == CaptureMode.Mjpg || m.PixelFormat == CaptureMode.Yuyv).ToList();
        if (usable.Count == 0) return null;

        var good = usable.Where(m => m.Width <= MaxWidth && m.Fps >= MinFps).ToList();
        if (good.Count > 0)
        {
            return good
                .OrderBy(AreaDistance)
                .ThenByDescending(m => m.Fps)
                .ThenBy(FormatRank)
                .First();
        }

        // Nenhum modo chega a 25 fps: fica com o mais fluido, perto de 720p.
        return usable
            .Where(m => m.Width <= MaxWidth)
            .DefaultIfEmpty(usable.OrderBy(m => m.Width).First())
            .OrderByDescending(m => m.Fps)
            .ThenBy(AreaDistance)
            .ThenBy(FormatRank)
            .First();
    }

    private static long AreaDistance(CaptureMode m) =>
        Math.Abs((long)m.Width * m.Height - (long)PreferredWidth * PreferredHeight);

    private static int FormatRank(CaptureMode m) => m.PixelFormat == CaptureMode.Mjpg ? 0 : 1;
}
