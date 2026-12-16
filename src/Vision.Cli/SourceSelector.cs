using System.Globalization;

using Vision.Core.Sources;
using Vision.Linux.Sources;

namespace Vision.Cli;

/// <summary>Monta a lista de fontes (celular primeiro, depois as webcams) e interpreta o <c>--source</c>.</summary>
internal static class SourceSelector
{
    public static IReadOnlyList<VideoSourceItem> Build(IReadOnlyList<V4l2CameraInfo> cameras) =>
        [VideoSourceItem.Phone, .. cameras.Select(c => new VideoSourceItem(c.Id, c.Name, false))];

    /// <summary>
    /// Acha a fonte pedida. Aceita <c>phone</c> (ou <c>celular</c>), o número da lista, o id, o nó
    /// <c>/dev/videoN</c> ou parte do nome. Um caminho que existe mas não está na lista também vale.
    /// </summary>
    /// <exception cref="ArgumentException">Nada bate, ou o nome bate com mais de uma webcam.</exception>
    public static VideoSourceItem Resolve(string arg, IReadOnlyList<VideoSourceItem> items, IReadOnlyList<V4l2CameraInfo> cameras, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;

        if (arg.Equals(VideoSourceItem.PhoneId, StringComparison.OrdinalIgnoreCase) ||
            arg.Equals("celular", StringComparison.OrdinalIgnoreCase))
            return VideoSourceItem.Phone;

        if (int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
        {
            return index < items.Count
                ? items[index]
                : throw new ArgumentException($"--source: não há fonte número {index} (veja --list-sources).");
        }

        var byPath = cameras.FirstOrDefault(c => c.Id == arg || c.DevicePath == arg ||
                                                 c.DevicePath == V4l2CameraFinder.ResolveDevicePath(arg));
        if (byPath is not null)
            return items.First(i => i.Id == byPath.Id);

        if (arg.StartsWith('/'))
        {
            return exists(arg)
                ? new VideoSourceItem(arg, arg, false)
                : throw new ArgumentException($"--source: {arg} não existe.");
        }

        var byName = cameras.Where(c => c.Name.Contains(arg, StringComparison.OrdinalIgnoreCase)).ToList();
        return byName.Count switch
        {
            1 => items.First(i => i.Id == byName[0].Id),
            0 => throw new ArgumentException($"--source: nenhuma fonte com \"{arg}\" (veja --list-sources)."),
            _ => throw new ArgumentException(
                $"--source: \"{arg}\" bate com {byName.Count} webcams ({string.Join(", ", byName.Select(c => c.Name))}); use o número ou o /dev/videoN."),
        };
    }

    /// <summary>A fonte depois de <paramref name="current"/>, voltando ao começo da lista.</summary>
    public static VideoSourceItem Next(IReadOnlyList<VideoSourceItem> items, VideoSourceItem current)
    {
        var position = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Id == current.Id)
            {
                position = i;
                break;
            }
        }
        return items[(position + 1) % items.Count];
    }
}
