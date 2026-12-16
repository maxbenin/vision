using Vision.Core.Backgrounds;
using Vision.Core.Effects.Teleport;
using Vision.Core.Effects.Teleport.Styles;

namespace Vision.Cli;

/// <summary>Interpreta --background, --teleport e --teleport-color, e faz o ciclo das teclas b e e.</summary>
internal static class EffectSelector
{
    private static readonly string[] NoneWords = ["none", "nenhum", "off", "sem"];

    /// <summary>
    /// Fundo pedido: "none", o número mostrado em --list-backgrounds, o caminho de um arquivo
    /// (que não precisa estar na biblioteca) ou o nome, inteiro ou parte única dele.
    /// </summary>
    public static BackgroundItem ResolveBackground(
        string arg, IReadOnlyList<BackgroundItem> library, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;

        if (NoneWords.Contains(arg, StringComparer.OrdinalIgnoreCase))
            return BackgroundItem.None;

        if (int.TryParse(arg, out var index))
            return index >= 0 && index < library.Count
                ? library[index]
                : throw new ArgumentException($"--background: não há fundo número {index} (veja --list-backgrounds).");

        if (arg.Contains('/') || exists(arg))
        {
            if (!exists(arg))
                throw new ArgumentException($"--background: o arquivo {arg} não existe.");
            try
            {
                return BackgroundLibrary.FromFile(arg);
            }
            catch (NotSupportedException ex)
            {
                throw new ArgumentException($"--background: formato não suportado ({ex.Message}).");
            }
        }

        var named = library.Where(i => !i.IsNone).ToList();
        var exact = named.FirstOrDefault(i => string.Equals(i.Name, arg, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        var partial = named.Where(i => i.Name.Contains(arg, StringComparison.OrdinalIgnoreCase)).ToList();
        return partial.Count switch
        {
            1 => partial[0],
            0 => throw new ArgumentException($"--background: nenhum fundo chamado \"{arg}\" (veja --list-backgrounds)."),
            _ => throw new ArgumentException(
                $"--background: \"{arg}\" serve para mais de um fundo: {string.Join(", ", partial.Select(p => p.Name))}."),
        };
    }

    /// <summary>
    /// Fundo salvo da última vez: o da biblioteca com o mesmo caminho ou, se for um arquivo
    /// de fora da biblioteca que ainda existe, ele mesmo. Nulo se não houver.
    /// </summary>
    public static BackgroundItem? FindSaved(string? path, IReadOnlyList<BackgroundItem> library, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        if (string.IsNullOrEmpty(path)) return null;

        var known = library.FirstOrDefault(i => string.Equals(i.FilePath, path, StringComparison.Ordinal));
        if (known is not null) return known;
        if (!exists(path)) return null;
        try
        {
            return BackgroundLibrary.FromFile(path);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException)
        {
            return null;
        }
    }

    /// <summary>Próximo fundo da lista, voltando ao "sem fundo" depois do último.</summary>
    public static BackgroundItem NextBackground(IReadOnlyList<BackgroundItem> library, BackgroundItem current)
    {
        int at = -1;
        for (int i = 0; i < library.Count; i++)
        {
            if (string.Equals(library[i].FilePath, current.FilePath, StringComparison.Ordinal))
            {
                at = i;
                break;
            }
        }
        return library[(at + 1) % library.Count];
    }

    /// <summary>Estilo pelo id (blink, beam...), pelo número de 1 a 13 ou pelo nome mostrado.</summary>
    public static ITeleportStyle ResolveStyle(string arg, IReadOnlyList<ITeleportStyle> styles)
    {
        if (int.TryParse(arg, out var number))
            return number >= 1 && number <= styles.Count
                ? styles[number - 1]
                : throw new ArgumentException($"--teleport: use um número de 1 a {styles.Count} (veja --list-teleports).");

        return styles.FirstOrDefault(s => string.Equals(s.Id, arg, StringComparison.OrdinalIgnoreCase))
               ?? styles.FirstOrDefault(s => string.Equals(s.Name, arg, StringComparison.OrdinalIgnoreCase))
               ?? throw new ArgumentException($"--teleport: estilo \"{arg}\" não existe (veja --list-teleports).");
    }

    public static ITeleportStyle NextStyle(IReadOnlyList<ITeleportStyle> styles, ITeleportStyle current)
    {
        int at = -1;
        for (int i = 0; i < styles.Count; i++)
        {
            if (ReferenceEquals(styles[i], current))
            {
                at = i;
                break;
            }
        }
        return styles[(at + 1) % styles.Count];
    }

    /// <summary>Cor do Ranger Teleport (estilo beam) pelo id: red, blue, green, yellow, pink ou white.</summary>
    public static BeamColor ResolveColor(string arg) =>
        LightBeamTeleportStyle.Colors.FirstOrDefault(c => string.Equals(c.Id, arg, StringComparison.OrdinalIgnoreCase))
        ?? LightBeamTeleportStyle.Colors.FirstOrDefault(c => string.Equals(c.Name, arg, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException(
            $"--teleport-color: use {string.Join(", ", LightBeamTeleportStyle.Colors.Select(c => c.Id))} (recebi \"{arg}\").");
}
