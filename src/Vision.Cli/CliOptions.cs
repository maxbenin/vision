using System.Globalization;

using Vision.Linux.VirtualCam;
using Vision.Protocol;

namespace Vision.Cli;

/// <summary>Para onde vão os quadros.</summary>
internal enum OutputKind
{
    /// <summary>Escreve direto no v4l2loopback (padrão).</summary>
    V4l2,

    /// <summary>Manda para o ffmpeg escrever no v4l2loopback (reserva).</summary>
    Ffmpeg,

    /// <summary>Não publica em lugar nenhum; só recebe e mede (teste de rede sem o módulo).</summary>
    None,
}

internal sealed record CliOptions
{
    public string Device { get; init; } = V4l2LoopbackCamera.DefaultDevice;
    public int Port { get; init; } = Ports.Frames;
    public int DiscoveryPort { get; init; } = Ports.Discovery;
    public bool Discovery { get; init; } = true;
    public OutputKind Output { get; init; } = OutputKind.V4l2;
    public bool Mirror { get; init; }
    public bool MirrorCamera { get; init; } = true;
    public string? Source { get; init; }
    public bool ListSources { get; init; }
    public string? Background { get; init; }
    public bool ListBackgrounds { get; init; }
    public string? TeleportStyle { get; init; }
    public string? TeleportColor { get; init; }
    public bool ListTeleports { get; init; }
    /// <summary>Nulo = usa o que está salvo (padrão: tenta a GPU).</summary>
    public bool? Gpu { get; init; }
    public double StatsSeconds { get; init; } = 2;
    public string? Language { get; init; }
    public bool ShowHelp { get; init; }

    public const string Usage = """
        Uso: vision-cli [opções]

        Recebe o vídeo do app Vision do celular, ou de uma webcam do computador,
        e publica na câmera virtual "Vision".

        Opções:
          --list-sources           lista as fontes (celular e webcams) e sai
          --source <fonte>         fonte inicial: phone, o número mostrado em --list-sources,
                                   /dev/videoN, o link de /dev/v4l/by-id ou parte do nome da webcam
                                   (padrão: a última usada; na primeira vez, o celular)
          --list-backgrounds       lista os fundos da biblioteca e sai
          --background <fundo>     fundo virtual: o número mostrado em --list-backgrounds, o nome,
                                   o caminho de uma imagem (jpg, png, bmp) ou vídeo (mp4, mov, avi,
                                   mkv, webm), ou none para desligar (padrão: o último usado)
          --list-teleports         lista os estilos de teletransporte e as cores e sai
          --teleport <estilo>      estilo do teletransporte: blink, beam, crows... ou o número de 1 a 13
          --teleport-color <cor>   cor do estilo beam: red, blue, green, yellow, pink ou white
          --gpu <auto|off>         auto tenta a GPU NVIDIA (CUDA) e cai para a CPU; off usa só a CPU
                                   (fica salvo; padrão auto)
          --device <caminho>       dispositivo do v4l2loopback (padrão /dev/video10)
          --port <n>               porta TCP dos quadros do celular (padrão 5000)
          --discovery-port <n>     porta UDP da descoberta (padrão 5001; o app Android só procura na 5001)
          --no-discovery           não responde à descoberta (o app Android deixa de achar o PC;
                                   serve para testar com o Vision.TestSender)
          --output <tipo>          v4l2 (padrão), ffmpeg (reserva) ou none (só recebe e mede)
          --mirror                 espelha a imagem do celular
          --no-mirror-camera       não espelha a webcam (por padrão ela sai espelhada, como num espelho)
          --stats <segundos>       intervalo das estatísticas no terminal (padrão 2; 0 desliga)
          --lang <código>          idioma das mensagens do núcleo (pt, en, pl...); padrão: o do sistema
          -h, --help               mostra esta ajuda

        Teclas com o app rodando: c troca para a próxima fonte, b troca de fundo,
        t teletransporta (some/aparece; precisa de um fundo), e troca o estilo do teletransporte,
        r gira 90°, m espelha, q sai (Ctrl+C também sai).
        """;

    /// <summary>Lê os argumentos. Lança <see cref="ArgumentException"/> com a mensagem para o usuário.</summary>
    public static CliOptions Parse(IReadOnlyList<string> args)
    {
        var options = new CliOptions();
        for (int i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            string Value()
            {
                if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException($"A opção {arg} precisa de um valor.");
                return args[++i];
            }

            options = arg switch
            {
                "-h" or "--help" => options with { ShowHelp = true },
                "--device" => options with { Device = Value() },
                "--port" => options with { Port = ParsePort(arg, Value()) },
                "--discovery-port" => options with { DiscoveryPort = ParsePort(arg, Value()) },
                "--no-discovery" => options with { Discovery = false },
                "--output" => options with { Output = ParseOutput(Value()) },
                "--mirror" => options with { Mirror = true },
                "--no-mirror-camera" => options with { MirrorCamera = false },
                "--source" => options with { Source = Value() },
                "--list-sources" => options with { ListSources = true },
                "--background" => options with { Background = Value() },
                "--list-backgrounds" => options with { ListBackgrounds = true },
                "--teleport" => options with { TeleportStyle = Value() },
                "--teleport-color" => options with { TeleportColor = Value() },
                "--list-teleports" => options with { ListTeleports = true },
                "--gpu" => options with { Gpu = ParseGpu(Value()) },
                "--stats" => options with { StatsSeconds = ParseSeconds(arg, Value()) },
                "--lang" => options with { Language = Value() },
                _ => throw new ArgumentException($"Opção desconhecida: {arg}"),
            };
        }
        return options;
    }

    private static int ParsePort(string name, string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535
            ? port
            : throw new ArgumentException($"{name}: porta inválida \"{value}\".");

    private static double ParseSeconds(string name, string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s >= 0
            ? s
            : throw new ArgumentException($"{name}: valor inválido \"{value}\".");

    private static bool ParseGpu(string value) => value.ToLowerInvariant() switch
    {
        "auto" or "on" or "cuda" => true,
        "off" or "cpu" => false,
        _ => throw new ArgumentException($"--gpu: use auto ou off (recebi \"{value}\")."),
    };

    private static OutputKind ParseOutput(string value) => value.ToLowerInvariant() switch
    {
        "v4l2" => OutputKind.V4l2,
        "ffmpeg" => OutputKind.Ffmpeg,
        "none" => OutputKind.None,
        _ => throw new ArgumentException($"--output: use v4l2, ffmpeg ou none (recebi \"{value}\")."),
    };
}
