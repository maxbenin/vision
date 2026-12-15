using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;

using Vision.Cli;
using Vision.Core.Engine;
using Vision.Core.Localization;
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

// A última fonte usada fica no mesmo settings.json do app gráfico; só ela é gravada pelo vision-cli.
var saved = AppSettings.Load();
VideoSourceItem initialSource;
try
{
    initialSource = options.Source is { } wanted
        ? SourceSelector.Resolve(wanted, sources, cameras)
        : sources.FirstOrDefault(s => s.Id == saved.LastSource) ?? VideoSourceItem.Phone;
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 64;
}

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
    {
        saved = AppSettings.Load();
        saved.LastSource = item.Id;
        saved.Save();
    }
}

if (cameras.Count > 0)
    Log($"Webcams: {string.Join(", ", cameras.Select(c => $"{c.Name} ({c.DevicePath})"))}. Tecla c troca de fonte.");
await SwitchTo(initialSource);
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
