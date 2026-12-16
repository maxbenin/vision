using Vision.Core.Effects;
using Vision.Core.Effects.Concealment;
using Vision.Core.Localization;
using Vision.Core.Segmentation;
using Vision.Core.Video;

namespace Vision.Core.Backgrounds;

/// <summary>
/// Liga e troca o fundo virtual do pipeline, sem depender de interface gráfica.
/// Usado pelo vision-cli e pelo app gráfico (que antes tinha essa lógica no ViewModel do WPF).
/// O modelo de segmentação só é carregado no primeiro fundo escolhido e fica carregado
/// até <see cref="ReloadModelAsync"/> ou <see cref="Dispose"/>.
/// </summary>
public sealed class BackgroundController(
    FramePipeline pipeline,
    Func<BackgroundMatter> createMatter,
    Func<IConcealment>? createConcealment = null) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Func<BackgroundMatter> _createMatter = createMatter;
    private BackgroundCompositor? _compositor;
    private volatile bool _active;

    public event Action<string>? StatusChanged;

    /// <summary>O fundo em uso; <see cref="BackgroundItem.None"/> quando não há fundo.</summary>
    public BackgroundItem Current { get; private set; } = BackgroundItem.None;

    /// <summary>Há um fundo personalizado no pipeline (condição para o teletransporte).</summary>
    public bool IsActive => _active;

    /// <summary>"GPU" ou "CPU", depois que o modelo foi carregado.</summary>
    public string? Provider => _compositor?.Provider;

    /// <summary>Por que a GPU pedida não foi usada; nulo se não foi pedida ou se funcionou.</summary>
    public string? ProviderError { get; private set; }

    /// <summary>
    /// Troca o fundo. Com <see cref="BackgroundItem.None"/> desliga a remoção de fundo.
    /// Devolve falso (e avisa em <see cref="StatusChanged"/>) se o arquivo ou o modelo falhar;
    /// nesse caso o pipeline fica sem fundo.
    /// </summary>
    public async Task<bool> ApplyAsync(BackgroundItem item)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (item.IsNone)
            {
                TurnOff();
                StatusChanged?.Invoke(Loc.T("Backgrounds.Off"));
                return true;
            }

            await EnsureCompositorAsync().ConfigureAwait(false);

            IBackgroundSource source = await Task.Run<IBackgroundSource>(() => item.IsVideo
                ? new VideoBackground(item.FilePath!)
                : new StaticBackground(item.FilePath!)).ConfigureAwait(false);

            _compositor!.ReplaceBackground(source)?.Dispose();
            pipeline.Teleport.Reset();
            pipeline.SetBackgroundCompositor(_compositor);
            Current = item;
            _active = true;
            StatusChanged?.Invoke(Loc.T("Backgrounds.Active", item.Name, _compositor.Provider));
            return true;
        }
        catch (Exception ex)
        {
            TurnOff();
            StatusChanged?.Invoke(Loc.T("Backgrounds.SetFailed", ex.Message));
            return false;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Descarta o modelo e carrega de novo (por exemplo depois de ligar ou desligar a GPU),
    /// reaplicando o fundo atual.
    /// </summary>
    public async Task ReloadModelAsync(Func<BackgroundMatter>? createMatter = null)
    {
        BackgroundItem current;
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (createMatter is not null)
                _createMatter = createMatter;
            current = Current;
            TurnOff();
            _compositor?.Dispose();
            _compositor = null;
            ProviderError = null;
        }
        finally
        {
            _lock.Release();
        }

        if (!current.IsNone)
            await ApplyAsync(current).ConfigureAwait(false);
    }

    /// <summary>
    /// Some ou reaparece com o estilo de teletransporte escolhido. Só funciona com um fundo
    /// personalizado, como no app original; sem fundo, avisa e devolve falso.
    /// </summary>
    public bool ToggleTeleport()
    {
        if (!_active)
        {
            StatusChanged?.Invoke(Loc.T("Teleport.HintNeedsBackground"));
            return false;
        }

        pipeline.Teleport.Toggle();
        return true;
    }

    private void TurnOff()
    {
        pipeline.SetBackgroundCompositor(null);
        _compositor?.ReplaceBackground(null)?.Dispose();
        pipeline.Teleport.Reset();
        Current = BackgroundItem.None;
        _active = false;
    }

    private async Task EnsureCompositorAsync()
    {
        if (_compositor is not null) return;

        StatusChanged?.Invoke(Loc.T("Backgrounds.LoadingModel"));
        var matter = await Task.Run(_createMatter).ConfigureAwait(false);
        ProviderError = matter.ProviderError;
        if (ProviderError is not null)
            StatusChanged?.Invoke(Loc.T("Backgrounds.GpuFallback", ProviderError));

        _compositor = new BackgroundCompositor(matter, createConcealment?.Invoke() ?? new InpaintConcealment());
        StatusChanged?.Invoke(Loc.T("Backgrounds.ModelReady", _compositor.Provider));
    }

    public void Dispose()
    {
        pipeline.SetBackgroundCompositor(null);
        _compositor?.Dispose();
        _compositor = null;
        _lock.Dispose();
    }
}
