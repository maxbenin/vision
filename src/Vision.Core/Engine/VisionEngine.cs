using Vision.Core.Localization;
using Vision.Core.Networking;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Core.Video;
using Vision.Core.VirtualCam;
using Vision.Protocol;

namespace Vision.Core.Engine;

/// <summary>Portas e opções do <see cref="VisionEngine"/>. Os padrões são os do app Android.</summary>
public sealed record VisionEngineOptions
{
    /// <summary>Porta TCP onde o celular manda os quadros. 0 = porta livre qualquer (testes).</summary>
    public int FramesPort { get; init; } = Ports.Frames;

    /// <summary>Porta UDP onde o celular procura o PC.</summary>
    public int DiscoveryPort { get; init; } = Ports.Discovery;

    /// <summary>Responder à descoberta por broadcast UDP.</summary>
    public bool EnableDiscovery { get; init; } = true;
}

/// <summary>Contadores do último intervalo, zerados a cada <see cref="VisionEngine.TakeStats"/>.</summary>
public readonly record struct EngineStats(int Frames, long Bytes, bool IsPhone, double ProcessingMs, double MattingMs);

/// <summary>
/// Liga as fontes de vídeo (celular pela rede ou câmera local), o <see cref="FramePipeline"/>
/// e a câmera virtual. Antes isso morava no MainViewModel do WPF; aqui não há nada de interface,
/// então o mesmo motor serve ao app do Windows, a um app de console ou ao futuro app Avalonia.
/// </summary>
/// <remarks>
/// Os eventos são disparados em threads de fundo. Quem tem interface deve passar para a
/// thread de UI antes de mexer em controles.
/// </remarks>
public sealed class VisionEngine : IDisposable
{
    private readonly AppSettings _settings;
    private readonly Func<VideoSourceItem, IVideoSource> _cameraFactory;
    private readonly VisionEngineOptions _options;
    private readonly FrameReceiver _receiver;
    private readonly DiscoveryResponder? _discovery;
    private readonly SemaphoreSlim _switchLock = new(1, 1);
    private readonly byte[] _blankFrame = new byte[OutputFormat.BufferSize];

    private IVirtualCamera? _virtualCamera;
    private IVideoSource? _camera;
    private volatile VideoSourceItem _source = VideoSourceItem.Phone;
    private string _phoneStatus = string.Empty;
    private volatile bool _outputEnabled;
    private volatile bool _phoneConnected;
    private volatile bool _cameraRunning;
    private int _frameCount;
    private long _byteCount;
    private bool _started;
    private bool _disposed;

    /// <param name="settings">Configurações do usuário (espelhamento padrão por fonte).</param>
    /// <param name="cameraFactory">Cria a fonte de vídeo local para um item que não é o celular.</param>
    /// <param name="options">Portas; nulo usa as do app Android.</param>
    public VisionEngine(AppSettings settings, Func<VideoSourceItem, IVideoSource> cameraFactory, VisionEngineOptions? options = null)
    {
        _settings = settings;
        _cameraFactory = cameraFactory;
        _options = options ?? new VisionEngineOptions();
        _receiver = new FrameReceiver(_options.FramesPort);
        if (_options.EnableDiscovery)
            _discovery = new DiscoveryResponder(_options.FramesPort, _options.DiscoveryPort);

        Pipeline = new FramePipeline();
        Pipeline.FrameReady += OnFrameComposed;

        _receiver.FrameReceived += OnPhoneFrame;
        _receiver.Connected += () =>
        {
            _phoneConnected = true;
            SourceStateChanged?.Invoke();
        };
        _receiver.Disconnected += () =>
        {
            _phoneConnected = false;
            SourceStateChanged?.Invoke();
            if (_source.IsPhone)
                ClearOutput();
        };
        _receiver.StatusChanged += status =>
        {
            _phoneStatus = status;
            if (_source.IsPhone)
                StatusChanged?.Invoke(status);
        };
    }

    /// <summary>O pipeline de composição (rotação, espelho, fundos, teletransporte).</summary>
    public FramePipeline Pipeline { get; }

    /// <summary>A fonte escolhida agora.</summary>
    public VideoSourceItem Source => _source;

    /// <summary>Se a fonte escolhida está entregando vídeo (celular conectado ou câmera rodando).</summary>
    public bool IsSourceConnected => _source.IsPhone ? _phoneConnected : _cameraRunning;

    /// <summary>Porta TCP real do receptor do celular (definida em <see cref="Start"/>).</summary>
    public int FramesPort => _receiver.Port;

    /// <summary>A câmera virtual em uso, se houver.</summary>
    public IVirtualCamera? VirtualCamera => _virtualCamera;

    /// <summary>Mensagem de estado já traduzida, para mostrar ao usuário.</summary>
    public event Action<string>? StatusChanged;

    /// <summary><see cref="IsSourceConnected"/> pode ter mudado.</summary>
    public event Action? SourceStateChanged;

    /// <summary>
    /// Quadro pronto (1280x720 BGR24) que acabou de ir para a câmera virtual, para prévia.
    /// O buffer é reaproveitado no quadro seguinte; copie se precisar guardar.
    /// </summary>
    public event Action<byte[]>? FrameOutput;

    /// <summary>A saída foi zerada (fonte caiu ou trocou); a câmera virtual recebeu um quadro preto.</summary>
    public event Action? OutputCleared;

    /// <summary>
    /// Liga o receptor do celular, a descoberta e a câmera virtual (pode ser nula).
    /// O motor passa a ser dono da câmera virtual e a descarta no <see cref="Dispose"/>.
    /// </summary>
    public void Start(IVirtualCamera? virtualCamera)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_started)
            throw new InvalidOperationException("VisionEngine already started.");

        _started = true;
        _virtualCamera = virtualCamera;
        _receiver.Start();
        _discovery?.Start();
    }

    /// <summary>Troca a fonte de vídeo. Pode ser chamada com o motor rodando; chamadas simultâneas são enfileiradas.</summary>
    public async Task SwitchSourceAsync(VideoSourceItem item)
    {
        await _switchLock.WaitAsync();
        try
        {
            _source = item;
            await StopCameraAsync();
            SourceStateChanged?.Invoke();
            ClearOutput();
            Pipeline.ResetRotation();
            Pipeline.SetMirror(DefaultMirror(item));

            if (item.IsPhone)
            {
                StatusChanged?.Invoke(PhoneStatusText());
                return;
            }

            StatusChanged?.Invoke(Loc.T("Camera.Starting", item.Name));
            var camera = _cameraFactory(item);
            camera.FrameArrived += OnCameraFrame;
            camera.Failed += message =>
            {
                _cameraRunning = false;
                SourceStateChanged?.Invoke();
                ClearOutput();
                StatusChanged?.Invoke(Loc.T("Camera.Stopped", message));
            };

            try
            {
                await camera.StartAsync();
                _camera = camera;
                _cameraRunning = true;
                SourceStateChanged?.Invoke();
                StatusChanged?.Invoke(Loc.T("Camera.Active", item.Name));
            }
            catch (Exception ex)
            {
                camera.FrameArrived -= OnCameraFrame;
                await camera.DisposeAsync();
                StatusChanged?.Invoke(Loc.T("Camera.StartFailed", ex.Message));
            }
        }
        finally
        {
            _switchLock.Release();
        }
    }

    /// <summary>Volta rotação e espelho ao padrão da fonte atual.</summary>
    public void ResetImage()
    {
        Pipeline.ResetRotation();
        Pipeline.SetMirror(DefaultMirror(_source));
    }

    /// <summary>Texto de estado da fonte atual no idioma atual (para quando o idioma muda).</summary>
    public string? DescribeStatus()
    {
        if (_source.IsPhone)
            return PhoneStatusText();
        return _camera is not null ? Loc.T("Camera.Active", _source.Name) : null;
    }

    /// <summary>Lê e zera os contadores de quadros e bytes desde a última chamada.</summary>
    public EngineStats TakeStats()
    {
        var frames = Interlocked.Exchange(ref _frameCount, 0);
        var bytes = Interlocked.Exchange(ref _byteCount, 0);
        return new EngineStats(frames, bytes, _source.IsPhone, Pipeline.ProcessingMs, Pipeline.MattingMs);
    }

    /// <summary>
    /// Se algum app está lendo a câmera virtual. Nulo quando não há câmera virtual
    /// ou ela não sabe responder.
    /// </summary>
    public bool? IsVirtualCameraInUse()
    {
        if (_virtualCamera is null) return null;

        try
        {
            return _virtualCamera.IsConnected;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or NotSupportedException)
        {
            return null;
        }
    }

    private string PhoneStatusText() =>
        string.IsNullOrEmpty(_phoneStatus) ? Loc.T("Phone.Waiting") : _phoneStatus;

    private bool DefaultMirror(VideoSourceItem source) =>
        source.IsPhone ? _settings.MirrorPhone : _settings.MirrorCameras;

    private async Task StopCameraAsync()
    {
        if (_camera is null) return;

        _cameraRunning = false;
        _camera.FrameArrived -= OnCameraFrame;
        await _camera.DisposeAsync();
        _camera = null;
    }

    private void OnCameraFrame(VideoFrame frame)
    {
        if (_source.IsPhone) return;

        _outputEnabled = true;
        Interlocked.Increment(ref _frameCount);
        Pipeline.Submit(frame);
    }

    private void OnPhoneFrame(byte[] jpeg, int deviceRotation)
    {
        if (!_source.IsPhone) return;

        _outputEnabled = true;
        Interlocked.Increment(ref _frameCount);
        Interlocked.Add(ref _byteCount, jpeg.Length);
        Pipeline.Submit(jpeg, deviceRotation);
    }

    private void OnFrameComposed(byte[] frame)
    {
        if (!_outputEnabled) return;

        _virtualCamera?.Send(frame);
        FrameOutput?.Invoke(frame);
    }

    private void ClearOutput()
    {
        _outputEnabled = false;
        _virtualCamera?.Send(_blankFrame);
        OutputCleared?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_camera is { } camera)
        {
            camera.FrameArrived -= OnCameraFrame;
            Task.Run(() => camera.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(2));
            _camera = null;
        }

        _receiver.Dispose();
        _discovery?.Dispose();
        _virtualCamera?.Dispose();
        Pipeline.Dispose();
        _switchLock.Dispose();
    }
}
