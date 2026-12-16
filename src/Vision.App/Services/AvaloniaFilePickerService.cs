using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Vision.App.Services;

/// <summary>Seletor de arquivos do sistema (portal do GNOME/KDE quando existe) pela janela informada.</summary>
public sealed class AvaloniaFilePickerService(Func<TopLevel?> topLevel) : IFilePickerService
{
    public async Task<string?> PickFileAsync(string title, string filterName, IReadOnlyList<string> patterns)
    {
        if (topLevel() is not { } top) return null;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(filterName) { Patterns = patterns }],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}
