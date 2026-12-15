using Vision.Linux.Desktop;

namespace Vision.Linux.Tests;

public sealed class AutostartEntryTests : IDisposable
{
    private readonly string _config = Directory.CreateTempSubdirectory("vision-autostart-").FullName;

    public void Dispose() => Directory.Delete(_config, recursive: true);

    [Fact]
    public void Enable_WritesDesktopEntryThatStartsMinimized()
    {
        var entry = new AutostartEntry(_config, "/usr/lib/vision/vision");
        Assert.False(entry.IsEnabled);

        entry.SetEnabled(true);

        Assert.Equal(Path.Combine(_config, "autostart", "vision.desktop"), entry.FilePath);
        var text = File.ReadAllText(entry.FilePath);
        Assert.StartsWith("[Desktop Entry]\n", text);
        Assert.Contains("Type=Application\n", text);
        Assert.Contains("Exec=/usr/lib/vision/vision --minimized\n", text);
        Assert.Contains("Icon=vision\n", text);
        Assert.True(entry.IsEnabled);
    }

    [Fact]
    public void Disable_RemovesTheFile_AndIsHarmlessWhenMissing()
    {
        var entry = new AutostartEntry(_config, "/usr/lib/vision/vision");
        entry.SetEnabled(true);
        entry.SetEnabled(false);
        Assert.False(File.Exists(entry.FilePath));
        entry.SetEnabled(false);
        Assert.False(entry.IsEnabled);
    }

    [Fact]
    public void IsEnabled_IgnoresHiddenEntriesAndOtherPrograms()
    {
        var entry = new AutostartEntry(_config, "/usr/lib/vision/vision");
        Directory.CreateDirectory(Path.GetDirectoryName(entry.FilePath)!);

        File.WriteAllText(entry.FilePath, "[Desktop Entry]\nExec=/usr/lib/vision/vision --minimized\nHidden=true\n");
        Assert.False(entry.IsEnabled);

        File.WriteAllText(entry.FilePath, "[Desktop Entry]\nExec=/outro/programa\n");
        Assert.False(entry.IsEnabled);
    }

    [Theory]
    [InlineData("/usr/bin/vision", "/usr/bin/vision")]
    [InlineData("/home/max/Meus Apps/vision", "\"/home/max/Meus Apps/vision\"")]
    [InlineData("/opt/a$b/vision", "\"/opt/a\\$b/vision\"")]
    public void Quote_FollowsTheDesktopEntrySpec(string path, string expected) =>
        Assert.Equal(expected, AutostartEntry.Quote(path));
}
