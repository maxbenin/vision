using System.Text;

namespace Vision.Linux.Desktop;

/// <summary>
/// Início automático ao entrar na sessão, pelo padrão do freedesktop:
/// um arquivo <c>vision.desktop</c> em <c>~/.config/autostart</c> (GNOME, KDE, XFCE...).
/// Faz o papel da chave Run do registro no app do Windows.
/// </summary>
public sealed class AutostartEntry
{
    public const string FileName = "vision.desktop";

    /// <summary>Argumento com que o início automático abre o app minimizado.</summary>
    public const string MinimizedArgument = "--minimized";

    /// <param name="configHome">Pasta de configuração; padrão <c>$XDG_CONFIG_HOME</c> ou <c>~/.config</c>.</param>
    /// <param name="executable">Programa a abrir; padrão o executável em uso.</param>
    public AutostartEntry(string? configHome = null, string? executable = null)
    {
        configHome ??= Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } xdg
            ? xdg
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        FilePath = Path.Combine(configHome, "autostart", FileName);
        Executable = executable ?? Environment.ProcessPath ?? "vision";
    }

    public string FilePath { get; }

    public string Executable { get; }

    /// <summary>Ligado se o arquivo existe, abre este programa e não está escondido.</summary>
    public bool IsEnabled
    {
        get
        {
            if (!File.Exists(FilePath)) return false;
            var lines = File.ReadAllLines(FilePath);
            bool hidden = lines.Any(l => l.Trim().Equals("Hidden=true", StringComparison.OrdinalIgnoreCase));
            return !hidden && lines.Any(l => l.StartsWith("Exec=", StringComparison.Ordinal) && l.Contains(Executable, StringComparison.Ordinal));
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(FilePath))
                File.Delete(FilePath);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, Content(), new UTF8Encoding(false));
    }

    internal string Content() => $"""
        [Desktop Entry]
        Type=Application
        Name=Vision
        Comment=Phone or webcam as a camera with virtual backgrounds
        Exec={Quote(Executable)} {MinimizedArgument}
        Icon=vision
        Terminal=false
        X-GNOME-Autostart-enabled=true

        """;

    /// <summary>Aspas do campo Exec (especificação Desktop Entry): só quando há espaço ou caractere reservado.</summary>
    internal static string Quote(string path)
    {
        if (path.All(c => char.IsLetterOrDigit(c) || "/._-+".Contains(c)))
            return path;

        var sb = new StringBuilder("\"");
        foreach (var c in path)
        {
            if (c is '"' or '`' or '$' or '\\')
                sb.Append('\\');
            sb.Append(c);
        }
        return sb.Append('"').ToString();
    }
}
