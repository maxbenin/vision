using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Vision.Core.Localization;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Linux.Sources;

namespace Vision.App.ViewModels;

/// <summary>Lista de fontes: o celular e as webcams V4L2 (sem a câmera virtual do próprio Vision).</summary>
public sealed partial class SourcesViewModel(AppSettings settings, Func<IReadOnlyList<V4l2CameraInfo>> findCameras) : ObservableObject
{
    private VideoSourceItem? _selected;
    private bool _refreshing;

    public ObservableCollection<VideoSourceItem> Items { get; } = [VideoSourceItem.Phone];

    public event Action<VideoSourceItem>? SourceChanged;

    public event Action<string>? StatusChanged;

    public VideoSourceItem? SelectedItem
    {
        get => _selected;
        set
        {
            if (_refreshing || value is null || ReferenceEquals(value, _selected)) return;

            _selected = value;
            OnPropertyChanged();
            settings.LastSource = value.Id;
            settings.Save();
            SourceChanged?.Invoke(value);
        }
    }

    public async Task LoadAsync()
    {
        await RefreshAsync();
        SelectedItem = Items.FirstOrDefault(i => i.Id == settings.LastSource) ?? VideoSourceItem.Phone;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        IReadOnlyList<V4l2CameraInfo> cameras;
        try
        {
            cameras = await Task.Run(findCameras);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusChanged?.Invoke(Loc.T("Sources.SearchFailed", ex.Message));
            return;
        }

        var selectedId = _selected?.Id;
        _refreshing = true;
        try
        {
            Items.Clear();
            Items.Add(VideoSourceItem.Phone);
            foreach (var camera in cameras)
                Items.Add(new VideoSourceItem(camera.Id, camera.Name, false));
        }
        finally
        {
            _refreshing = false;
        }

        if (selectedId is not null)
        {
            if (Items.FirstOrDefault(i => i.Id == selectedId) is { } match)
            {
                _selected = match;
                OnPropertyChanged(nameof(SelectedItem));
            }
            else
            {
                SelectedItem = VideoSourceItem.Phone;
            }
        }

        StatusChanged?.Invoke(cameras.Count switch
        {
            0 => Loc.T("Sources.None"),
            1 => Loc.T("Sources.One"),
            _ => Loc.T("Sources.Many", cameras.Count),
        });
    }
}
