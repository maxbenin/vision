using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Vision.Core.Engine;
using Vision.Core.Localization;
using Vision.Desktop.Services;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Desktop.Sources;
using Vision.Core.Video;
using Vision.Desktop.VirtualCam;

namespace Vision.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly VisionEngine _engine;
    private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private readonly WriteableBitmap _previewBitmap = new(OutputFormat.Width, OutputFormat.Height, 96, 96, PixelFormats.Bgr24, null);
    private readonly byte[] _previewBuffer = new byte[OutputFormat.BufferSize];
    private readonly byte[] _blankFrame = new byte[OutputFormat.BufferSize];

    private int _previewPending;
    private volatile bool _previewEnabled;
    private readonly AppSettings _settings = AppSettings.Load();
    private Func<string> _virtualCameraText = () => string.Empty;

    public SourcesViewModel Sources { get; }

    public BackgroundsViewModel Backgrounds { get; }

    public TeleportStylesViewModel TeleportStyles { get; }

    public UpdatesViewModel Updates { get; }

    public MainViewModel()
    {
        Preview = _previewBitmap;
        Status = Loc.T("App.Starting");
        Stats = string.Empty;
        VirtualCameraStatus = string.Empty;

        _engine = new VisionEngine(_settings, item => new LocalCamera(item.Id));
        var pipeline = _engine.Pipeline;

        Sources = new SourcesViewModel(_settings);
        Sources.StatusChanged += s => _dispatcher.BeginInvoke(() => Status = s);
        Sources.SourceChanged += item => _ = _engine.SwitchSourceAsync(item);

        Backgrounds = new BackgroundsViewModel(pipeline, _settings, new FilePickerService());
        Backgrounds.StatusChanged += s => _dispatcher.BeginInvoke(() => Status = s);

        TeleportStyles = new TeleportStylesViewModel(pipeline.Teleport, _settings);
        Updates = new UpdatesViewModel(_settings);
        Backgrounds.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BackgroundsViewModel.IsActive))
            {
                TeleportCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(TeleportHint));
            }
        };

        pipeline.StageFailed += message => _dispatcher.BeginInvoke(() =>
        {
            Backgrounds.Reset();
            Status = message;
        });
        _engine.StatusChanged += s => _dispatcher.BeginInvoke(() => Status = s);
        _engine.SourceStateChanged += NotifySourceState;
        _engine.FrameOutput += OnFrameOutput;
        _engine.OutputCleared += OnOutputCleared;
        _statsTimer.Tick += (_, _) =>
        {
            UpdateStats();
            UpdateVirtualCameraUsage();
        };
        Loc.LanguageChanged += OnLanguageChanged;
    }

    [ObservableProperty]
    public partial ImageSource Preview { get; set; }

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

    public string TeleportHint => CanTeleport()
        ? Loc.T("Teleport.HintReady")
        : Loc.T("Teleport.HintNeedsBackground");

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

    public bool StartWithWindows
    {
        get => StartupService.IsEnabled;
        set
        {
            try
            {
                StartupService.SetEnabled(value);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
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

    private static readonly string?[] LanguageCodes = [null, .. Loc.Languages.Select(l => l.Code)];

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
            _ = Backgrounds.ReloadModelAsync();
        }
    }

    public string AppVersion { get; } = "Vision " + (Assembly.GetEntryAssembly()?
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? string.Empty);

    public void Start()
    {
        if (!_settings.RememberSession)
        {
            _settings.LastBackground = null;
            _settings.LastSource = null;
        }

        _engine.Start(CreateVirtualCamera());
        _statsTimer.Start();
        Backgrounds.Load();
        TeleportStyles.Load();
        _ = Sources.LoadAsync();
        Updates.Start();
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
    private void OpenRepository() =>
        Process.Start(new ProcessStartInfo("https://github.com/adamosmanski/Vision") { UseShellExecute = true });

    [RelayCommand]
    private void OpenSupport() =>
        Process.Start(new ProcessStartInfo("https://buycoffee.to/laos144") { UseShellExecute = true });

    private SoftcamCamera? CreateVirtualCamera()
    {
        SoftcamCamera? camera = null;
        try
        {
            camera = new SoftcamCamera();
            _virtualCameraText = () => Loc.T(IsVirtualCameraInUse ? "VirtualCam.InUse" : "VirtualCam.Active");
            IsVirtualCameraActive = true;
        }
        catch (DllNotFoundException)
        {
            _virtualCameraText = () => Loc.T("VirtualCam.Missing");
        }
        catch (InvalidOperationException ex)
        {
            _virtualCameraText = () => Loc.T("VirtualCam.Error", ex.Message);
        }
        VirtualCameraStatus = _virtualCameraText();
        return camera;
    }

    private void OnLanguageChanged()
    {
        VirtualCameraStatus = _virtualCameraText();
        OnPropertyChanged(nameof(TeleportHint));

        if (_engine.DescribeStatus() is { } status)
            Status = status;
    }

    [RelayCommand(CanExecute = nameof(CanTeleport))]
    private void Teleport() => _engine.Pipeline.Teleport.Toggle();

    private bool CanTeleport() => Backgrounds.IsActive;

    // TODO [DO ROZWOJU] Teleportacja bez własnego tła (niewidzialność) – wyłączona; teleport działa tylko z własnym tłem.
    // [RelayCommand]
    // private async Task TeleportAsync()
    // {
    //     if (!await Backgrounds.EnsureTeleportReadyAsync()) return;
    //
    //     // TODO [DO ROZWOJU] Zapamiętywanie tła (niewidzialność bez własnego tła) – funkcja wyłączona, do dokończenia w przyszłości.
    //     // if (Backgrounds.SelectedItem is not { IsNone: false } && !Backgrounds.HasCleanPlate)
    //     //     Status = "Wskazówka: najpierw „Zapamiętaj tło” (Z) – wtedy znikniesz bez śladu";
    //
    //     _pipeline.Teleport.Toggle();
    // }
    private void OnFrameOutput(byte[] frame)
    {
        _previewEnabled = true;
        if (Interlocked.Exchange(ref _previewPending, 1) == 1) return;

        Buffer.BlockCopy(frame, 0, _previewBuffer, 0, OutputFormat.BufferSize);
        _dispatcher.BeginInvoke(() =>
        {
            if (_previewEnabled)
            {
                _previewBitmap.WritePixels(
                    new Int32Rect(0, 0, OutputFormat.Width, OutputFormat.Height),
                    _previewBuffer, OutputFormat.Stride, 0);
            }
            Interlocked.Exchange(ref _previewPending, 0);
        });
    }

    public bool IsSourceConnected => _engine.IsSourceConnected;

    private void NotifySourceState() =>
        _dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(IsSourceConnected)));

    private void OnOutputCleared()
    {
        _previewEnabled = false;
        _dispatcher.BeginInvoke(() => _previewBitmap.WritePixels(
            new Int32Rect(0, 0, OutputFormat.Width, OutputFormat.Height),
            _blankFrame, OutputFormat.Stride, 0));
    }

    private void UpdateVirtualCameraUsage()
    {
        if (_engine.IsVirtualCameraInUse() is not { } inUse) return;
        if (inUse == IsVirtualCameraInUse) return;
        IsVirtualCameraInUse = inUse;
        VirtualCameraStatus = _virtualCameraText();
    }

    private void UpdateStats()
    {
        var stats = _engine.TakeStats();
        var bandwidth = stats.IsPhone ? $" · {stats.Bytes * 8 / 1_000_000.0:F1} Mb/s" : string.Empty;
        Stats = Loc.T("Stats.Format", stats.Frames, bandwidth, stats.ProcessingMs, stats.MattingMs);
    }

    public void Dispose()
    {
        _statsTimer.Stop();
        Loc.LanguageChanged -= OnLanguageChanged;
        Backgrounds.Dispose();
        _engine.Dispose();
        Updates.InstallOnExit();
        Updates.Dispose();
    }
}