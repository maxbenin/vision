using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;

using Vision.Cli;
using Vision.Core;
using Vision.Core.Backgrounds;
using Vision.Core.Effects.Teleport;
using Vision.Core.Effects.Teleport.Styles;
using Vision.Core.Engine;
using Vision.Core.Localization;
using Vision.Core.Segmentation;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Core.VirtualCam;
using Vision.Linux.Sources;
using Vision.Linux.VirtualCam;

CliOptions options;
try
{
    options = CliOptions.Parse(args);
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine("Use --help para ver as opções.");
    return 64;
}

if (options.ShowHelp)
{
    Console.WriteLine(CliOptions.Usage);
    return 0;
}

Loc.Initialize(options.Language);

static void Log(string message) =>
    Console.WriteLine($"[{DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}] {message}");

// 0. Fontes: celular e webcams (a câmera virtual do --device nunca aparece na lista)
var finder = new V4l2CameraFinder { Exclude = [options.Device] };
var cameras = finder.FindAll();
var sources = SourceSelector.Build(cameras);

if (options.ListSources)
{
    Console.WriteLine("Fontes (use o número, o nome ou o caminho em --source):");
    Console.WriteLine($"  0  phone  {VideoSourceItem.Phone.Name}, app Vision do celular pela rede");
    for (int i = 0; i < cameras.Count; i++)
    {
        var c = cameras[i];
        var id = c.Id == c.DevicePath ? c.DevicePath : $"{c.DevicePath}  {c.Id}";
        Console.WriteLine($"  {i + 1}  {c.Name}  {id}");
    }
    if (cameras.Count == 0)
        Console.WriteLine("  (nenhuma webcam encontrada em /sys/class/video4linux)");
    return 0;
}

// Fundos (embutidos e os adicionados pelo app gráfico) e estilos de teletransporte
var library = BackgroundLibrary.Load();
if (options.ListBackgrounds)
{
    Console.WriteLine("Fundos (use o número, o nome ou o caminho em --background):");
    for (int i = 0; i < library.Count; i++)
    {
        var b = library[i];
        Console.WriteLine(b.IsNone
            ? $"  {i}  none  {b.Name}"
            : $"  {i}  {b.Name}{(b.IsVideo ? " (vídeo)" : "")}  {b.FilePath}");
    }
    Console.WriteLine($"Fundos adicionados ficam em {AppPaths.UserBackgrounds}; --background também aceita qualquer arquivo.");
    return 0;
}

if (options.ListTeleports)
{
    var all = TeleportStyleCatalog.CreateAll();
    Console.WriteLine("Estilos de teletransporte (use o número ou o id em --teleport):");
    for (int i = 0; i < all.Count; i++)
        Console.WriteLine($"  {i + 1,2}  {all[i].Id,-13} {all[i].Name}");
    Console.WriteLine($"Cores do estilo beam (--teleport-color): {string.Join(", ", LightBeamTeleportStyle.Colors.Select(c => c.Id))}");
    foreach (var style in all)
        style.Dispose();
    return 0;
}

// Fonte, fundo, estilo e GPU ficam no mesmo settings.json do app gráfico. O vision-cli grava
// só o que ele mesmo mudou, relendo o arquivo antes, para não desfazer o que o app gráfico salvou.
var saved = AppSettings.Load();
void Persist(Action<AppSettings> change)
{
    saved = AppSettings.Load();
    change(saved);
    saved.Save();
}

VideoSourceItem initialSource;
BackgroundItem initialBackground;
string styleId;
BeamColor beamColor;
try
{
    initialSource = options.Source is { } wanted
        ? SourceSelector.Resolve(wanted, sources, cameras)
        : sources.FirstOrDefault(s => s.Id == saved.LastSource) ?? VideoSourceItem.Phone;

    initialBackground = options.Background is { } bg
        ? EffectSelector.ResolveBackground(bg, library)
        : EffectSelector.FindSaved(saved.LastBackground, library) ?? BackgroundItem.None;

    var catalog = TeleportStyleCatalog.CreateAll();
    try
    {
        styleId = options.TeleportStyle is { } st
            ? EffectSelector.ResolveStyle(st, catalog).Id
            : catalog.FirstOrDefault(c => c.Id == saved.TeleportStyle)?.Id ?? catalog[0].Id;
    }
    finally
    {
        foreach (var style in catalog)
            style.Dispose();
    }

    beamColor = options.TeleportColor is { } color
        ? EffectSelector.ResolveColor(color)
        : LightBeamTeleportStyle.Colors.FirstOrDefault(c => c.Id == saved.TeleportColor) ?? LightBeamTeleportStyle.Colors[0];
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 64;
}

bool useGpu = options.Gpu ?? saved.UseGpu;
if (options.Gpu is { } gpu && gpu != saved.UseGpu)
    Persist(s => s.UseGpu = gpu);
if (options.TeleportStyle is not null && styleId != saved.TeleportStyle)
    Persist(s => s.TeleportStyle = styleId);
if (options.TeleportColor is not null && beamColor.Id != saved.TeleportColor)
    Persist(s => s.TeleportColor = beamColor.Id);

// 1. Câmera virtual
IVirtualCamera? camera = null;
try
{
    switch (options.Output)
    {
        case OutputKind.V4l2:
            var v4l2 = new V4l2LoopbackCamera(options.Device);
            Log($"Câmera virtual \"{v4l2.CardName}\" em {v4l2.DevicePath} ({V4l2LoopbackCamera.FormatDescription})");
            camera = v4l2;
            break;
        case OutputKind.Ffmpeg:
            var ffmpeg = new FfmpegVirtualCamera(options.Device);
            Log($"Câmera virtual em {ffmpeg.DevicePath} via ffmpeg (yuv420p 1280x720 a 30 fps)");
            camera = ffmpeg;
            break;
        case OutputKind.None:
            Log("Sem câmera virtual (--output none): só recebendo e medindo.");
            break;
    }
}
catch (VirtualCameraException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine("Para testar só a rede, sem câmera virtual, use --output none.");
    return 2;
}

if (camera is PacedVirtualCamera paced)
{
    paced.Failed += message => Log($"Câmera virtual: {message}");
    paced.Recovered += () => Log("Câmera virtual voltou a receber quadros.");
}

// 2. Motor (celular -> pipeline -> câmera virtual)
var settings = new AppSettings { MirrorPhone = options.Mirror, MirrorCameras = options.MirrorCamera };
var engineOptions = new VisionEngineOptions
{
    FramesPort = options.Port,
    DiscoveryPort = options.DiscoveryPort,
    EnableDiscovery = options.Discovery,
};

VisionEngine engine;
LinuxCamera? currentWebcam = null;
try
{
    engine = new VisionEngine(
        settings,
        item =>
        {
            var webcam = new LinuxCamera(item.Id);
            currentWebcam = webcam;
            return webcam;
        },
        engineOptions);
    engine.StatusChanged += Log;
    engine.Pipeline.StageFailed += message => Log($"Pipeline: {message}");
    engine.Start(camera);
}
catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
{
    camera?.Dispose();
    Console.Error.WriteLine(
        $"A porta {options.Port}/tcp ou {options.DiscoveryPort}/udp já está em uso. " +
        "Outro Vision está aberto? Feche-o ou use --port e --discovery-port.");
    return 3;
}

async Task SwitchTo(VideoSourceItem item)
{
    currentWebcam = null;
    await engine.SwitchSourceAsync(item); // aplica o espelho padrão da fonte e manda um quadro preto
    if (!item.IsPhone && engine.IsSourceConnected && currentWebcam is { } webcam)
        Log($"Webcam {webcam.DevicePath}: {webcam.Mode}");

    if (saved.LastSource != item.Id)
        Persist(s => s.LastSource = item.Id);
}

// Fundo virtual e teletransporte. O modelo RVM só é carregado quando há um fundo.
var teleport = engine.Pipeline.Teleport;
teleport.Style = teleport.Styles.First(s => s.Id == styleId);
foreach (var beam in teleport.Styles.OfType<LightBeamTeleportStyle>())
    beam.Color = beamColor;

var backgrounds = new BackgroundController(engine.Pipeline, () => BackgroundMatter.CreateDefault(useGpu));
backgrounds.StatusChanged += Log;

async Task ApplyBackground(BackgroundItem item)
{
    if (await backgrounds.ApplyAsync(item) && saved.LastBackground != item.FilePath)
        Persist(s => s.LastBackground = item.FilePath);
}

string StyleDescription(ITeleportStyle style) =>
    style is LightBeamTeleportStyle beamStyle ? $"{style.Name} ({style.Id}, {beamStyle.Color.Name})" : $"{style.Name} ({style.Id})";

if (cameras.Count > 0)
    Log($"Webcams: {string.Join(", ", cameras.Select(c => $"{c.Name} ({c.DevicePath})"))}. Tecla c troca de fonte.");
await SwitchTo(initialSource);
if (!initialBackground.IsNone)
    await ApplyBackground(initialBackground);
Log($"Teletransporte: {StyleDescription(teleport.Style)}. Tecla t some/aparece (precisa de um fundo), e troca o estilo, b troca o fundo.");
Log(options.Discovery
    ? $"Descoberta automática ligada na porta {options.DiscoveryPort}/udp. Abra o Vision no celular, na mesma rede."
    : $"Descoberta desligada: o app Android não vai achar este PC. Quadros aceitos em {string.Join(", ", LocalAddresses())} porta {engine.FramesPort}.");

// 3. Saída: Ctrl+C, SIGTERM ou tecla q
using var quit = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    quit.Cancel();
};
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
{
    ctx.Cancel = true;
    quit.Cancel();
});

var keys = Task.CompletedTask;
if (!Console.IsInputRedirected)
{
    keys = Task.Run(async () =>
    {
        while (!quit.IsCancellationRequested)
        {
            if (!Console.KeyAvailable)
            {
                await Task.Delay(50);
                continue;
            }

            switch (char.ToLowerInvariant(Console.ReadKey(intercept: true).KeyChar))
            {
                case 'c':
                    // Relista as webcams: uma pode ter sido plugada depois de abrir o app.
                    cameras = finder.FindAll();
                    sources = SourceSelector.Build(cameras);
                    await SwitchTo(SourceSelector.Next(sources, engine.Source));
                    break;
                case 'b':
                    // Relista: o app gráfico pode ter adicionado fundos.
                    library = BackgroundLibrary.Load();
                    await ApplyBackground(EffectSelector.NextBackground(library, backgrounds.Current));
                    break;
                case 't':
                    if (backgrounds.ToggleTeleport())
                        Log(teleport.Current == TeleportEffect.State.Vanishing
                            ? $"Sumindo ({teleport.Style.Name})..."
                            : $"Aparecendo ({teleport.Style.Name})...");
                    break;
                case 'e':
                    teleport.Style = EffectSelector.NextStyle(teleport.Styles, teleport.Style);
                    Persist(s => s.TeleportStyle = teleport.Style.Id);
                    Log($"Teletransporte: {StyleDescription(teleport.Style)}");
                    break;
                case 'r':
                    engine.Pipeline.RotateClockwise();
                    Log("Girou 90°.");
                    break;
                case 'm':
                    engine.Pipeline.ToggleMirror();
                    Log("Espelho trocado.");
                    break;
                case 'q':
                    quit.Cancel();
                    break;
            }
        }
    });
}

// 4. Estatísticas
var process = Process.GetCurrentProcess();
var clock = Stopwatch.StartNew();
var lastWall = clock.Elapsed;
var lastCpu = process.TotalProcessorTime;
long lastWritten = (camera as PacedVirtualCamera)?.FramesWritten ?? 0;
var interval = options.StatsSeconds > 0 ? TimeSpan.FromSeconds(options.StatsSeconds) : Timeout.InfiniteTimeSpan;

try
{
    while (!quit.IsCancellationRequested)
    {
        await Task.Delay(interval, quit.Token);

        var stats = engine.TakeStats();
        var wall = clock.Elapsed;
        process.Refresh();
        var cpu = process.TotalProcessorTime;
        var seconds = (wall - lastWall).TotalSeconds;
        var cpuPercent = (cpu - lastCpu).TotalSeconds / seconds * 100;
        lastWall = wall;
        lastCpu = cpu;

        var line = !engine.IsSourceConnected
            ? "sem fonte"
            : stats.IsPhone
                ? $"celular: {stats.Frames / seconds:0.0} fps, {stats.Bytes / seconds / 1_000_000:0.00} MB/s, processamento {stats.ProcessingMs:0.0} ms"
                : $"webcam: {stats.Frames / seconds:0.0} fps, processamento {stats.ProcessingMs:0.0} ms";
        if (backgrounds.IsActive)
            line += $" | fundo na {backgrounds.Provider}: segmentação {engine.Pipeline.MattingMs:0.0} ms";
        if (camera is PacedVirtualCamera p)
        {
            var written = p.FramesWritten;
            line += $" | câmera virtual: {(written - lastWritten) / seconds:0.0} fps";
            lastWritten = written;
        }
        Log($"{line} | CPU {cpuPercent:0}% ({Environment.ProcessorCount} núcleos = {Environment.ProcessorCount * 100}%)");
    }
}
catch (OperationCanceledException)
{
}

Log("Encerrando...");
await keys;
backgrounds.Dispose();
engine.Dispose(); // descarta também a câmera virtual
return 0;

static IEnumerable<string> LocalAddresses()
{
    var addresses = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                    && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(a => a.Address.ToString())
        .ToList();
    return addresses.Count > 0 ? addresses : ["o IP deste PC"];
}
