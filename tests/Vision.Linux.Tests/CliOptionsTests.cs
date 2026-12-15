using Vision.Cli;

namespace Vision.Linux.Tests;

public class CliOptionsTests
{
    [Fact]
    public void Defaults_MatchAndroidApp()
    {
        var o = CliOptions.Parse([]);
        Assert.Equal("/dev/video10", o.Device);
        Assert.Equal(5000, o.Port);
        Assert.Equal(5001, o.DiscoveryPort);
        Assert.True(o.Discovery);
        Assert.Equal(OutputKind.V4l2, o.Output);
    }

    [Fact]
    public void ParsesAllOptions()
    {
        var o = CliOptions.Parse(["--device", "/dev/video11", "--port", "6000", "--discovery-port", "6001",
            "--no-discovery", "--output", "ffmpeg", "--mirror", "--stats", "0.5", "--lang", "pt"]);
        Assert.Equal("/dev/video11", o.Device);
        Assert.Equal(6000, o.Port);
        Assert.Equal(6001, o.DiscoveryPort);
        Assert.False(o.Discovery);
        Assert.Equal(OutputKind.Ffmpeg, o.Output);
        Assert.True(o.Mirror);
        Assert.Equal(0.5, o.StatsSeconds);
        Assert.Equal("pt", o.Language);
    }

    [Fact]
    public void ParsesSourceOptions()
    {
        var o = CliOptions.Parse(["--source", "/dev/video0", "--no-mirror-camera", "--list-sources"]);
        Assert.Equal("/dev/video0", o.Source);
        Assert.False(o.MirrorCamera);
        Assert.True(o.ListSources);

        var d = CliOptions.Parse([]);
        Assert.Null(d.Source);
        Assert.True(d.MirrorCamera);
        Assert.False(d.ListSources);
    }

    [Fact]
    public void ParsesEffectOptions()
    {
        var o = CliOptions.Parse(["--background", "praia", "--teleport", "beam", "--teleport-color", "pink",
            "--gpu", "off", "--list-backgrounds", "--list-teleports"]);
        Assert.Equal("praia", o.Background);
        Assert.Equal("beam", o.TeleportStyle);
        Assert.Equal("pink", o.TeleportColor);
        Assert.False(o.Gpu);
        Assert.True(o.ListBackgrounds);
        Assert.True(o.ListTeleports);

        Assert.True(CliOptions.Parse(["--gpu", "auto"]).Gpu);
        var d = CliOptions.Parse([]);
        Assert.Null(d.Gpu);
        Assert.Null(d.Background);
    }

    [Theory]
    [InlineData("--source")]
    [InlineData("--background")]
    [InlineData("--teleport")]
    [InlineData("--gpu", "maybe")]
    [InlineData("--port", "0")]
    [InlineData("--port", "abc")]
    [InlineData("--output", "x11")]
    [InlineData("--bogus")]
    [InlineData("--device")]
    public void RejectsBadInput(params string[] args)
    {
        Assert.Throws<ArgumentException>(() => CliOptions.Parse(args));
    }
}
