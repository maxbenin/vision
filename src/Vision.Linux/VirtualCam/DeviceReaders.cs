namespace Vision.Linux.VirtualCam;

/// <summary>
/// Descobre se outro programa está com um dispositivo aberto, olhando os descritores em
/// <c>/proc/&lt;pid&gt;/fd</c>. O v4l2loopback não conta quem está lendo, então este é o jeito
/// de acender o aviso "em uso" da câmera virtual.
/// </summary>
/// <remarks>
/// Só enxerga processos do mesmo usuário (os de outros usuários não deixam ler a pasta fd),
/// o que cobre navegadores e apps de videochamada. Leitores rápidos, como
/// <c>v4l2-ctl --list-devices</c>, podem acender o aviso por um instante.
/// </remarks>
public static class DeviceReaders
{
    /// <summary>Verdadeiro se algum processo além de <paramref name="selfPid"/> tem o dispositivo aberto.</summary>
    public static bool IsOpenByAnotherProcess(string devicePath, string procRoot = "/proc", int? selfPid = null)
    {
        var target = Resolve(devicePath);
        var self = selfPid ?? Environment.ProcessId;

        IEnumerable<string> processes;
        try
        {
            processes = Directory.EnumerateDirectories(procRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        foreach (var dir in processes)
        {
            if (!int.TryParse(Path.GetFileName(dir), out var pid) || pid == self) continue;
            if (HasOpen(Path.Combine(dir, "fd"), target)) return true;
        }
        return false;
    }

    private static bool HasOpen(string fdDir, string target)
    {
        try
        {
            foreach (var fd in Directory.EnumerateFileSystemEntries(fdDir))
            {
                string? link;
                try
                {
                    link = new FileInfo(fd).LinkTarget;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                if (link == target) return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // O processo terminou ou é de outro usuário.
        }
        return false;
    }

    /// <summary>Segue links como /dev/v4l/by-id/… até o nó real (/dev/videoN).</summary>
    private static string Resolve(string path)
    {
        try
        {
            return new FileInfo(path).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.GetFullPath(path);
        }
        catch (IOException)
        {
            return Path.GetFullPath(path);
        }
    }
}
