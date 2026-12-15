using System.IO;
using System.Text.Json;

namespace Vision.Core.Settings;

public sealed class AppSettings
{
    public string? LastBackground { get; set; }

    public string? TeleportStyle { get; set; }

    public string? TeleportColor { get; set; }

    public string? LastSource { get; set; }

    public bool MirrorCameras { get; set; } = true;

    public bool MirrorPhone { get; set; }

    public bool StartMinimized { get; set; }

    public bool RememberSession { get; set; } = true;

    public bool UseGpu { get; set; } = true;

    public string? Language { get; set; }

    public int UpdateMode { get; set; }

    public DateTime? LastUpdateCheck { get; set; }

    public string? SkippedVersion { get; set; }

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(AppPaths.SettingsFile)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile)) ?? new()
                : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.UserData);
            File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}