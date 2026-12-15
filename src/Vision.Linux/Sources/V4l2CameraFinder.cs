using System.Globalization;

namespace Vision.Linux.Sources;

/// <summary>
/// Lista as webcams pelo <c>/sys/class/video4linux</c>. Fica só com os nós que capturam vídeo
/// (webcams USB criam um segundo nó, de metadados) e tira a câmera virtual do v4l2loopback, como o
/// app do Windows tira a Softcam. Os caminhos são propriedades para os testes usarem pastas falsas.
/// </summary>
public sealed class V4l2CameraFinder
{
    public string SysClassRoot { get; init; } = "/sys/class/video4linux";

    public string DevRoot { get; init; } = "/dev";

    public string ByIdRoot { get; init; } = "/dev/v4l/by-id";

    /// <summary>Nós a esconder além do v4l2loopback, por exemplo o <c>--device</c> da câmera virtual.</summary>
    public IReadOnlyCollection<string> Exclude { get; init; } = [];

    internal Func<string, V4l2DeviceCaps?> QueryCaps { get; init; } = V4l2Device.TryQueryCaps;

    public IReadOnlyList<V4l2CameraInfo> FindAll()
    {
        if (!Directory.Exists(SysClassRoot)) return [];

        var excluded = Exclude.Select(RealPath).ToHashSet(StringComparer.Ordinal);
        var byId = StableIds();
        var found = new List<V4l2CameraInfo>();

        // No sysfs real, cada videoN é um link para a pasta do dispositivo.
        foreach (var dir in Directory.EnumerateFileSystemEntries(SysClassRoot, "video*")
                     .Select(Path.GetFileName)
                     .OfType<string>()
                     .OrderBy(NodeNumber))
        {
            var node = Path.Combine(DevRoot, dir);
            if (excluded.Contains(RealPath(node))) continue;

            var sys = Path.Combine(SysClassRoot, dir);
            if (IsLoopbackInSysfs(sys)) continue;

            string name;
            string driver;
            var caps = QueryCaps(node);
            if (caps is { } c)
            {
                if (c.IsLoopback || !c.CanCapture) continue;
                name = c.Card;
                driver = c.Driver;
            }
            else
            {
                // Sem permissão para abrir: decide pelo sysfs, e o erro de acesso aparece ao iniciar.
                if (ReadSys(sys, "index") is { } index && index != "0") continue;
                name = ReadSys(sys, "name") ?? dir;
                driver = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(name)) name = dir;
            var id = byId.TryGetValue(RealPath(node), out var link) ? link : node;
            found.Add(new V4l2CameraInfo(id, node, name.Trim(), driver));
        }

        // Duas webcams iguais: acrescenta o nó para dar para distinguir.
        var repeated = found.GroupBy(f => f.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return found
            .Select(f => repeated.Contains(f.Name) ? f with { Name = $"{f.Name} ({Path.GetFileName(f.DevicePath)})" } : f)
            .ToList();
    }

    /// <summary>
    /// Converte o <see cref="V4l2CameraInfo.Id"/> no nó atual (segue o link do by-id).
    /// Devolve o próprio texto se ele não for um link.
    /// </summary>
    public static string ResolveDevicePath(string id) => RealPath(id);

    private Dictionary<string, string> StableIds()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(ByIdRoot)) return map;

        // "-video-index0" é o nó de vídeo; "-index1" costuma ser o de metadados.
        foreach (var link in Directory.EnumerateFileSystemEntries(ByIdRoot)
                     .OrderBy(l => l.EndsWith("-video-index0", StringComparison.Ordinal) ? 0 : 1)
                     .ThenBy(l => l, StringComparer.Ordinal))
        {
            var target = RealPath(link);
            if (target != link)
                map.TryAdd(target, link);
        }
        return map;
    }

    private static string RealPath(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.LinkTarget is null) return Path.GetFullPath(path);
            return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return path;
        }
    }

    private static bool IsLoopbackInSysfs(string sysDir)
    {
        try
        {
            var device = new DirectoryInfo(Path.Combine(sysDir, "device"));
            return device.LinkTarget?.Contains("v4l2loopback", StringComparison.Ordinal) == true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? ReadSys(string dir, string file)
    {
        try
        {
            var path = Path.Combine(dir, file);
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int NodeNumber(string name) =>
        int.TryParse(name.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;
}
