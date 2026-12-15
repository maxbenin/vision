using System.IO;

using OpenCvSharp;
using Vision.Core.Localization;

namespace Vision.Core.Backgrounds;

public static class BackgroundLibrary
{
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp"];
    private static readonly string[] VideoExtensions = [".mp4", ".mov", ".avi", ".mkv", ".webm"];
    private const int ThumbnailWidth = 192;

    /// <summary>Padrões para o seletor de arquivos ("*.jpg", "*.mp4"...).</summary>
    public static IReadOnlyList<string> FilePatterns { get; } =
        ImageExtensions.Concat(VideoExtensions).Select(e => "*" + e).ToArray();

    public static List<BackgroundItem> Load()
    {
        var items = new List<BackgroundItem> { BackgroundItem.None };
        items.AddRange(FromFolder(AppPaths.BuiltInBackgrounds, userAdded: false));
        items.AddRange(FromFolder(AppPaths.UserBackgrounds, userAdded: true));
        return items;
    }

    public static BackgroundItem Import(string sourcePath)
    {
        Directory.CreateDirectory(AppPaths.UserBackgrounds);

        var name = Path.GetFileNameWithoutExtension(sourcePath);
        var extension = Path.GetExtension(sourcePath);
        var target = Path.Combine(AppPaths.UserBackgrounds, name + extension);
        for (int n = 1; File.Exists(target); n++)
            target = Path.Combine(AppPaths.UserBackgrounds, $"{name} ({n}){extension}");

        File.Copy(sourcePath, target);
        return Create(target, userAdded: true);
    }

    /// <summary>
    /// Descreve um arquivo de imagem ou vídeo sem copiá-lo para a biblioteca
    /// (o vision-cli aceita qualquer caminho em --background).
    /// </summary>
    public static BackgroundItem FromFile(string path)
    {
        if (!IsSupported(path))
            throw new NotSupportedException(Loc.T("Backgrounds.Filter") + ": " +
                string.Join(", ", ImageExtensions.Concat(VideoExtensions)));
        if (!File.Exists(path))
            throw new FileNotFoundException(path, path);
        return new BackgroundItem
        {
            Name = Path.GetFileNameWithoutExtension(path),
            FilePath = Path.GetFullPath(path),
            IsVideo = IsVideo(path),
        };
    }

    private static IEnumerable<BackgroundItem> FromFolder(string folder, bool userAdded)
    {
        if (!Directory.Exists(folder)) yield break;

        foreach (var file in Directory.EnumerateFiles(folder).Where(IsSupported).Order())
        {
            BackgroundItem? item;
            try
            {
                item = Create(file, userAdded);
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or OpenCVException)
            {
                continue;
            }
            yield return item;
        }
    }

    private static bool IsSupported(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return ImageExtensions.Contains(extension) || VideoExtensions.Contains(extension);
    }

    private static bool IsVideo(string path) =>
        VideoExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static BackgroundItem Create(string file, bool userAdded) => new()
    {
        Name = Path.GetFileNameWithoutExtension(file),
        FilePath = file,
        IsVideo = IsVideo(file),
        IsUserAdded = userAdded,
        ThumbnailPng = IsVideo(file) ? VideoThumbnail(file) : ImageThumbnail(file),
    };

    private static byte[] ImageThumbnail(string file)
    {
        using var image = Cv2.ImRead(file, ImreadModes.Color);
        if (image.Empty())
            throw new NotSupportedException(file);
        return EncodeThumbnail(image);
    }

    private static byte[]? VideoThumbnail(string file)
    {
        using var capture = new VideoCapture(file);
        using var frame = new Mat();
        if (!capture.IsOpened() || !capture.Read(frame) || frame.Empty())
            return null;

        return EncodeThumbnail(frame);
    }

    internal static byte[] EncodeThumbnail(Mat image)
    {
        using var small = new Mat();
        int height = Math.Max(1, (int)(ThumbnailWidth * (double)image.Height / image.Width));
        Cv2.Resize(image, small, new OpenCvSharp.Size(ThumbnailWidth, height), 0, 0, InterpolationFlags.Area);
        Cv2.ImEncode(".png", small, out var png);
        return png;
    }
}