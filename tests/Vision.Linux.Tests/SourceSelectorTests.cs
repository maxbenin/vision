using Vision.Cli;
using Vision.Core.Sources;
using Vision.Linux.Sources;

namespace Vision.Linux.Tests;

public class SourceSelectorTests
{
    private static readonly V4l2CameraInfo[] Cameras =
    [
        new("/dev/v4l/by-id/usb-Logitech_C920-video-index0", "/dev/video0", "HD Pro Webcam C920", "uvcvideo"),
        new("/dev/video2", "/dev/video2", "Integrated Camera", "uvcvideo"),
    ];

    private static readonly IReadOnlyList<VideoSourceItem> Items = SourceSelector.Build(Cameras);

    [Fact]
    public void Build_PutsPhoneFirst()
    {
        Assert.Equal(["phone", Cameras[0].Id, "/dev/video2"], Items.Select(i => i.Id));
        Assert.True(Items[0].IsPhone);
    }

    [Theory]
    [InlineData("phone", "phone")]
    [InlineData("celular", "phone")]
    [InlineData("0", "phone")]
    [InlineData("1", "/dev/v4l/by-id/usb-Logitech_C920-video-index0")]
    [InlineData("/dev/video0", "/dev/v4l/by-id/usb-Logitech_C920-video-index0")]
    [InlineData("c920", "/dev/v4l/by-id/usb-Logitech_C920-video-index0")]
    [InlineData("integrated", "/dev/video2")]
    public void Resolve_AcceptsManyForms(string arg, string expectedId)
    {
        Assert.Equal(expectedId, SourceSelector.Resolve(arg, Items, Cameras).Id);
    }

    [Fact]
    public void Resolve_UnlistedExistingPath_IsAccepted()
    {
        var item = SourceSelector.Resolve("/dev/video7", Items, Cameras, _ => true);
        Assert.Equal("/dev/video7", item.Id);
        Assert.False(item.IsPhone);
    }

    [Theory]
    [InlineData("9")]
    [InlineData("/dev/video7")]
    [InlineData("nada")]
    [InlineData("cam")] // bate com as duas
    public void Resolve_RejectsUnknownOrAmbiguous(string arg)
    {
        Assert.Throws<ArgumentException>(() => SourceSelector.Resolve(arg, Items, Cameras, _ => false));
    }

    [Fact]
    public void Next_CyclesThroughList()
    {
        Assert.Equal(Items[1], SourceSelector.Next(Items, Items[0]));
        Assert.Equal(Items[0], SourceSelector.Next(Items, Items[2]));
        Assert.Equal(Items[0], SourceSelector.Next(Items, new VideoSourceItem("/dev/sumiu", "x", false)));
    }
}
