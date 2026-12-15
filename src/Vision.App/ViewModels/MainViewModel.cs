using System.Net.Sockets;
using System.Reflection;

using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using OpenCvSharp;

using Vision.App.Services;
using Vision.Core.Backgrounds;
using Vision.Core.Engine;
using Vision.Core.Localization;
using Vision.Core.Segmentation;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Core.Video;
using Vision.Core.VirtualCam;
using Vision.Linux.Desktop;
using Vision.Linux.Sources;
using Vision.Linux.VirtualCam;

namespace Vision.App.ViewModels;

/// <summary>O que a janela usa do sistema; os testes trocam as partes que tocam hardware, rede e disco.</summary>
public sealed record MainViewModelServices
{
    public required AppSettings Settings { get; init; }

    public required IFilePickerService FilePicker { get; init; }

    public IUrlLauncher Urls { get; init; } = new SystemUrlLauncher();

    public AutostartEntry Autostart { get; init; } = new();

    /// <summary>Cria a câmera virtual; lança <see cref="VirtualCameraException"/> sem o v4l2loopback.</summary>
    public Func<IVirtualCamera> CreateVirtualCamera { get; init; } = () => new V4l2LoopbackCamera();

    public Func<VideoSourceItem, IVideoSource> CreateCamera { get; init; } = item => new LinuxCamera(item.Id);

    public Func<IReadOnlyList<V4l2CameraInfo>> FindCameras { get; init; } =
        () => new V4l2CameraFinder { Exclude = [V4l2LoopbackCamera.DefaultDevice] }.FindAll();

    public Func<bool, BackgroundMatter> CreateMatter { get; init; } = BackgroundMatter.CreateDefault;

    public VisionEngineOptions EngineOptions { get; init; } = new();

    /// <summary>Roda na thread da interface.</summary>
    public Action<Action> Post { get; init; } = action => Dispatcher.UIThread.Post(action);
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public const string RepositoryUrl = "https://github.com/maxbenin/vision";
    public const string OriginalRepositoryUrl = "https://github.com/adamosmanski/Vision";
    public const string ReleasesUrl = RepositoryUrl + "/releases";
    public const string SupportUrl = "https://buycoffee.to/laos144";

    private static readonly string?[] LanguageCodes = [null, .. Loc.Languages.Select(l => l.Code)];

    private readonly MainViewModelServices _services;
    private readonly AppSettings _settings;
    private readonly VisionEngine _engine;
    private readonly BackgroundController _backgrounds;
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Action<Action> _post;

    private readonly byte[] _previewBgra = new byte[OutputFormat.Width * OutputFormat.Height * 4];
    private int _previewPending;
    private volatile bool _previewEnabled;
    private bool _started;
    private Func<string> _virtualCameraText = () => string.Empty;

    public MainViewModel(MainViewModelServices services)
    {
        _services = services;
        _settings = services.Settings;
        _post = services.Post;

        Preview = new WriteableBitmap(
            new PixelSize(OutputFormat.Width, OutputFormat.Height), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, AlphaFormat.Opaque);
        ClearPreview();
        Status = Loc.T("App.Starting");
        Stats = string.Empty;
        VirtualCameraStatus = string.Empty;

        _engine = new VisionEngine(_settings, services.CreateCamera, services.EngineOptions);
        var pipeline = _engine.Pipeline;

        _backgrounds = new BackgroundController(pipeline, () => services.CreateMatter(_settings.UseGpu));

        Sources = new SourcesViewModel(_settings, services.FindCameras);
        Sources.StatusChanged += SetStatus;
        Sources.SourceChanged += item => _ = _engine.SwitchSourceAsync(item);

        Backgrounds = new BackgroundsViewModel(_backgrounds, _settings, services.FilePicker, _post);
        Backgrounds.StatusChanged += SetStatus;
        Backgrounds.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BackgroundsViewModel.IsActive))
            {
                TeleportCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(CanTeleportNow));
                OnPropertyChanged(nameof(TeleportHint));
            }
        };

        TeleportStyles = new TeleportStylesViewModel(pipeline.Teleport, _settings);

        pipeline.StageFailed += message => _post(() =>
        {
            Backgrounds.Reset();
            Status = message;
        });
        _engine.StatusChanged += SetStatus;
        _engine.SourceStateChanged += () => _post(() => OnPropertyChanged(nameof(IsSourceConnected)));
        _engine.FrameOutput += OnFrameOutput;
        _engine.OutputCleared += OnOutputCleared;
        _statsTimer.Tick += (_, _) =>
        {
            UpdateStats();
            UpdateVirtualCameraUsage();
        };
        Loc.LanguageChanged += OnLanguageChanged;
    }

    public SourcesViewModel Sources { get; }

    public BackgroundsViewModel Backgrounds { get; }

    public TeleportStylesViewModel TeleportStyles { get; }

    /// <summary>Prévia 1280x720; o conteúdo muda no lugar e <see cref="PreviewUpdated"/> avisa a tela para redesenhar.</summary>
    public WriteableBitmap Preview { get; }

    public event Action? PreviewUpdated;

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial string Stats { get; set; }

    [ObservableProperty]
    public partial string VirtualCameraStatus { get; set; }

    [ObservableProperty]
    public partial bool IsVirtualCameraActive { get; set; }

    [ObservableProperty]
    public partial bool IsVirtualCameraInUse { get; set; }

    /// <summary>Câmera virtual com problema: sem o módulo ou com erro de escrita.</summary>
    public bool IsVirtualCameraMissing => !IsVirtualCameraActive;

    partial void OnIsVirtualCameraActiveChanged(bool value) => OnPropertyChanged(nameof(IsVirtualCameraMissing));

    public bool IsSourceConnected => _engine.IsSourceConnected;

    public string? ActivePanel
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;

            OnPropertyChanged(nameof(IsPanelOpen));
            OnPropertyChanged(nameof(IsBackgroundsPanel));
            OnPropertyChanged(nameof(IsTeleportPanel));
            OnPropertyChanged(nameof(IsHelpPanel));
            OnPropertyChanged(nameof(IsSettingsPanel));
        }
    }

    public bool IsPanelOpen => ActivePanel is not null;
    public bool IsBackgroundsPanel => ActivePanel == "Backgrounds";
    public bool IsTeleportPanel => ActivePanel == "Teleport";
    public bool IsHelpPanel => ActivePanel == "Help";
    public bool IsSettingsPanel => ActivePanel == "Settings";

    public bool CanTeleportNow => CanTeleport();

    public string TeleportHint => Loc.T(CanTeleport() ? "Teleport.HintReady" : "Teleport.HintNeedsBackground");

    public bool MirrorCameras
    {
        get => _settings.MirrorCameras;
        set
        {
            if (_settings.MirrorCameras == value) return;
            _settings.MirrorCameras = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public bool MirrorPhone
    {
        get => _settings.MirrorPhone;
        set
        {
            if (_settings.MirrorPhone == value) return;
            _settings.MirrorPhone = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>Início automático ao entrar na sessão (arquivo em ~/.config/autostart).</summary>
    public bool StartWithSystem
    {
        get => _services.Autostart.IsEnabled;
        set
        {
            try
            {
                _services.Autostart.SetEnabled(value);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Status = Loc.T("Startup.Failed", ex.Message);
            }
            OnPropertyChanged();
        }
    }

    public bool StartMinimized
    {
        get => _settings.StartMinimized;
        set
        {
            if (_settings.StartMinimized == value) return;
            _settings.StartMinimized = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public bool RememberSession
    {
        get => _settings.RememberSession;
        set
        {
            if (_settings.RememberSession == value) return;
            _settings.RememberSession = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<LocalizedText> MattingDevices { get; } =
    [
        new(() => Loc.T("Matting.Gpu")),
        new(() => Loc.T("Matting.Cpu")),
    ];

    public int MattingDeviceIndex
    {
        get => _settings.UseGpu ? 0 : 1;
        set
        {
            if (value < 0) return;
            bool useGpu = value == 0;
            if (_settings.UseGpu == useGpu) return;
            _settings.UseGpu = useGpu;
            _settings.Save();
            OnPropertyChanged();
            _ = Backgrounds.ReloadModelAsync(() => _services.CreateMatter(useGpu));
        }
    }

    public IReadOnlyList<LocalizedText> Languages { get; } =
    [
        new(() => Loc.T("Language.Auto")),
        .. Loc.Languages.Select(l => new LocalizedText(() => l.NativeName)),
    ];

    public int LanguageIndex
    {
        get => Math.Max(0, Array.IndexOf(LanguageCodes, _settings.Language));
        set
        {
            if (value < 0 || value >= LanguageCodes.Length || LanguageCodes[value] == _settings.Language) return;
            _settings.Language = LanguageCodes[value];
            _settings.Save();
            OnPropertyChanged();
            Loc.SetLanguage(_settings.Language);
        }
    }

    private static readonly string VersionNumber = Assembly.GetEntryAssembly()?
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? string.Empty;

    public string AppVersion { get; } = "Vision " + VersionNumber;

    /// <summary>Versão instalada e onde saem as novas (o .deb não se atualiza sozinho).</summary>
    public LocalizedText UpdatesInfo { get; } = new(() => Loc.T("Settings.UpdatesInfo", VersionNumber));

    /// <summary>Liga rede, câmera virtual e fonte. Chamado quando a janela abre.</summary>
    public void Start()
    {
        if (_started) return;
        _started = true;

        if (!_settings.RememberSession)
        {
            _settings.LastBackground = null;
            _settings.LastSource = null;
        }

        var virtualCamera = CreateVirtualCamera();
        try
        {
            _engine.Start(virtualCamera);
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            virtualCamera?.Dispose();
            Status = Loc.T("App.PortInUse", _services.EngineOptions.FramesPort, _services.EngineOptions.DiscoveryPort);
            return;
        }

        _statsTimer.Start();
        Backgrounds.Load();
        TeleportStyles.Load();
        _ = Sources.LoadAsync();
    }

    [RelayCommand]
    private void RotateRight() => _engine.Pipeline.RotateClockwise();

    [RelayCommand]
    private void RotateLeft() => _engine.Pipeline.RotateCounterClockwise();

    [RelayCommand]
    private void Mirror() => _engine.Pipeline.ToggleMirror();

    [RelayCommand]
    private void ResetImage() => _engine.ResetImage();

    [RelayCommand]
    private void TogglePanel(string panel) => ActivePanel = ActivePanel == panel ? null : panel;

    [RelayCommand]
    private void OpenRepository() => _services.Urls.Open(RepositoryUrl);

    /// <summary>"Verificar agora": abre a página de versões no navegador.</summary>
    [RelayCommand]
    private void CheckForUpdates() => _services.Urls.Open(ReleasesUrl);

    [RelayCommand]
    private void OpenSupport() => _services.Urls.Open(SupportUrl);

    [RelayCommand(CanExecute = nameof(CanTeleport))]
    private void Teleport() => _backgrounds.ToggleTeleport();

    private bool CanTeleport() => Backgrounds.IsActive;

    /// <summary>Estado do teletransporte agora (para os testes).</summary>
    internal Vision.Core.Effects.Teleport.TeleportEffect.State TeleportState => _engine.Pipeline.Teleport.Current;

    private IVirtualCamera? CreateVirtualCamera()
    {
        try
        {
            var camera = _services.CreateVirtualCamera();
            if (camera is PacedVirtualCamera paced)
            {
                paced.Failed += message => _post(() =>
                {
                    IsVirtualCameraActive = false;
                    _virtualCameraText = () => Loc.T("VirtualCam.Error", message);
                    VirtualCameraStatus = _virtualCameraText();
                });
                paced.Recovered += () => _post(() =>
                {
                    IsVirtualCameraActive = true;
                    _virtualCameraText = ActiveText;
                    VirtualCameraStatus = _virtualCameraText();
                });
            }
            _virtualCameraText = ActiveText;
            IsVirtualCameraActive = true;
            VirtualCameraStatus = _virtualCameraText();
            return camera;
        }
        catch (VirtualCameraException ex)
        {
            // Sem o nó /dev/video10, o módulo não está carregado; com ele, é outro problema (permissão, formato).
            _virtualCameraText = File.Exists(V4l2LoopbackCamera.DefaultDevice)
                ? () => Loc.T("VirtualCam.Error", ex.Message)
                : () => Loc.T("VirtualCam.Missing");
            IsVirtualCameraActive = false;
            VirtualCameraStatus = _virtualCameraText();
            return null;
        }
    }

    private string ActiveText() => Loc.T(IsVirtualCameraInUse ? "VirtualCam.InUse" : "VirtualCam.Active");

    private void SetStatus(string status) => _post(() => Status = status);

    private void OnLanguageChanged()
    {
        VirtualCameraStatus = _virtualCameraText();
        OnPropertyChanged(nameof(TeleportHint));
        UpdateStats(takeNew: false);

        if (_engine.DescribeStatus() is { } status)
            Status = status;
    }

    private void OnFrameOutput(byte[] frame)
    {
        _previewEnabled = true;
        if (Interlocked.Exchange(ref _previewPending, 1) == 1) return;

        // BGR24 -> BGRA aqui, fora da thread da interface; lá só copia para o bitmap.
        using (var src = Mat.FromPixelData(OutputFormat.Height, OutputFormat.Width, MatType.CV_8UC3, frame))
        using (var dst = Mat.FromPixelData(OutputFormat.Height, OutputFormat.Width, MatType.CV_8UC4, _previewBgra))
            Cv2.CvtColor(src, dst, ColorConversionCodes.BGR2BGRA);

        _post(() =>
        {
            if (_previewEnabled)
            {
                CopyToPreview(_previewBgra);
                PreviewUpdated?.Invoke();
            }
            Interlocked.Exchange(ref _previewPending, 0);
        });
    }

    private void OnOutputCleared()
    {
        _previewEnabled = false;
        _post(() =>
        {
            ClearPreview();
            PreviewUpdated?.Invoke();
        });
    }

    private void CopyToPreview(byte[] bgra)
    {
        using var fb = Preview.Lock();
        int stride = OutputFormat.Width * 4;
        if (fb.RowBytes == stride)
        {
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, fb.Address, bgra.Length);
            return;
        }

        for (int y = 0; y < OutputFormat.Height; y++)
            System.Runtime.InteropServices.Marshal.Copy(bgra, y * stride, fb.Address + y * fb.RowBytes, stride);
    }

    private void ClearPreview()
    {
        using var fb = Preview.Lock();
        var row = new byte[OutputFormat.Width * 4];
        for (int x = 3; x < row.Length; x += 4)
            row[x] = 0xFF;
        for (int y = 0; y < OutputFormat.Height; y++)
            System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, row.Length);
    }

    private void UpdateVirtualCameraUsage()
    {
        if (_engine.IsVirtualCameraInUse() is not { } inUse || inUse == IsVirtualCameraInUse) return;
        IsVirtualCameraInUse = inUse;
        VirtualCameraStatus = _virtualCameraText();
    }

    private EngineStats _lastStats;

    private void UpdateStats(bool takeNew = true)
    {
        if (takeNew)
            _lastStats = _engine.TakeStats();
        var stats = _lastStats;
        var bandwidth = stats.IsPhone ? $" · {stats.Bytes * 8 / 1_000_000.0:F1} Mb/s" : string.Empty;
        Stats = Loc.T("Stats.Format", stats.Frames, bandwidth, stats.ProcessingMs, stats.MattingMs);
    }

    public void Dispose()
    {
        _statsTimer.Stop();
        Loc.LanguageChanged -= OnLanguageChanged;
        _backgrounds.Dispose();
        _engine.Dispose();
    }
}
