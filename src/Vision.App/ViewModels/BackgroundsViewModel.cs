using System.Collections.ObjectModel;

using Avalonia.Media.Imaging;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Vision.App.Services;
using Vision.Core.Backgrounds;
using Vision.Core.Localization;
using Vision.Core.Settings;

namespace Vision.App.ViewModels;

/// <summary>Um quadradinho da lista de fundos.</summary>
public sealed class BackgroundTile : LocalizedText
{
    private Bitmap? _thumbnail;
    private bool _thumbnailLoaded;

    public BackgroundTile(BackgroundItem item)
        : base(() => item.IsNone ? Loc.T("Backgrounds.None") : item.Name) => Item = item;

    public BackgroundItem Item { get; }

    public bool IsNone => Item.IsNone;

    public bool IsVideo => Item.IsVideo;

    /// <summary>Miniatura, criada só quando a lista aparece pela primeira vez.</summary>
    public Bitmap? Thumbnail
    {
        get
        {
            if (_thumbnailLoaded) return _thumbnail;
            _thumbnailLoaded = true;
            if (Item.ThumbnailPng is { Length: > 0 } png)
            {
                try
                {
                    using var stream = new MemoryStream(png);
                    _thumbnail = new Bitmap(stream);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
                {
                    _thumbnail = null;
                }
            }
            return _thumbnail;
        }
    }
}

/// <summary>Painel de fundos. A troca em si fica no <see cref="BackgroundController"/> do Vision.Core.</summary>
public sealed partial class BackgroundsViewModel : ObservableObject
{
    private readonly BackgroundController _controller;
    private readonly AppSettings _settings;
    private readonly IFilePickerService _filePicker;
    private readonly Action<Action> _post;
    private bool _suppressApply;

    public BackgroundsViewModel(BackgroundController controller, AppSettings settings, IFilePickerService filePicker, Action<Action> post)
    {
        _controller = controller;
        _settings = settings;
        _filePicker = filePicker;
        _post = post;
        _controller.StatusChanged += s => StatusChanged?.Invoke(s);
    }

    public event Action<string>? StatusChanged;

    public ObservableCollection<BackgroundTile> Items { get; } = [];

    public BackgroundTile? SelectedItem
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && !_suppressApply)
                _ = ApplyAsync(value);
        }
    }

    public bool IsActive => _controller.IsActive;

    /// <summary>A troca de fundo que está em andamento (para os testes esperarem por ela).</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    public void Load()
    {
        Items.Clear();
        foreach (var item in BackgroundLibrary.Load())
            Items.Add(new BackgroundTile(item));

        var last = Items.FirstOrDefault(t => !t.IsNone &&
            string.Equals(t.Item.FilePath, _settings.LastBackground, StringComparison.Ordinal));

        if (last is not null)
            SelectedItem = last;
        else
            SelectWithoutApplying(Items.FirstOrDefault(t => t.IsNone));
    }

    /// <summary>Depois de uma falha no pipeline: volta a "sem fundo" sem tentar aplicar de novo.</summary>
    public void Reset()
    {
        SelectWithoutApplying(Items.FirstOrDefault(t => t.IsNone));
        _ = _controller.ApplyAsync(BackgroundItem.None);
        OnPropertyChanged(nameof(IsActive));
    }

    public Task ReloadModelAsync(Func<Vision.Core.Segmentation.BackgroundMatter> createMatter) =>
        Pending = ReloadCoreAsync(createMatter);

    [RelayCommand]
    private async Task AddAsync()
    {
        var path = await _filePicker.PickFileAsync(Loc.T("Backgrounds.PickTitle"), Loc.T("Backgrounds.Filter"), BackgroundLibrary.FilePatterns);
        if (path is null) return;

        try
        {
            var tile = new BackgroundTile(BackgroundLibrary.Import(path));
            Items.Add(tile);
            SelectedItem = tile;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            StatusChanged?.Invoke(Loc.T("Backgrounds.AddFailed", ex.Message));
        }
    }

    private Task ApplyAsync(BackgroundTile? tile) => Pending = ApplyCoreAsync(tile?.Item ?? BackgroundItem.None);

    private async Task ApplyCoreAsync(BackgroundItem item)
    {
        bool ok = await _controller.ApplyAsync(item);
        _post(() =>
        {
            if (ok)
            {
                _settings.LastBackground = item.FilePath;
                _settings.Save();
            }
            else
            {
                SelectWithoutApplying(Items.FirstOrDefault(t => t.IsNone));
            }
            OnPropertyChanged(nameof(IsActive));
        });
    }

    private async Task ReloadCoreAsync(Func<Vision.Core.Segmentation.BackgroundMatter> createMatter)
    {
        await _controller.ReloadModelAsync(createMatter);
        _post(() =>
        {
            if (!_controller.IsActive)
                SelectWithoutApplying(Items.FirstOrDefault(t => t.IsNone));
            OnPropertyChanged(nameof(IsActive));
        });
    }

    private void SelectWithoutApplying(BackgroundTile? tile)
    {
        _suppressApply = true;
        SelectedItem = tile;
        _suppressApply = false;
    }
}
