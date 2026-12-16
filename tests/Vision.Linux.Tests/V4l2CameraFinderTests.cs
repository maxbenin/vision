using Vision.Linux.Sources;

namespace Vision.Linux.Tests;

/// <summary>Lista de webcams montada sobre pastas falsas no lugar do /sys e do /dev.</summary>
public sealed class V4l2CameraFinderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("vision-finder-").FullName;
    private readonly string _sys;
    private readonly string _dev;
    private readonly string _byId;
    private readonly Dictionary<string, V4l2DeviceCaps?> _caps = new();

    public V4l2CameraFinderTests()
    {
        _sys = Directory.CreateDirectory(Path.Combine(_root, "sys")).FullName;
        _dev = Directory.CreateDirectory(Path.Combine(_root, "dev")).FullName;
        _byId = Directory.CreateDirectory(Path.Combine(_root, "dev", "v4l", "by-id")).FullName;
    }

    private void AddNode(string name, string sysName, string index, V4l2DeviceCaps? caps, string? deviceLink = null)
    {
        var sys = Directory.CreateDirectory(Path.Combine(_sys, name)).FullName;
        File.WriteAllText(Path.Combine(sys, "name"), sysName + "\n");
        File.WriteAllText(Path.Combine(sys, "index"), index + "\n");
        if (deviceLink is not null)
        {
            var target = Directory.CreateDirectory(Path.Combine(_root, "devices", deviceLink)).FullName;
            Directory.CreateSymbolicLink(Path.Combine(sys, "device"), target);
        }
        File.WriteAllText(Path.Combine(_dev, name), string.Empty);
        _caps[Path.Combine(_dev, name)] = caps;
    }

    private V4l2CameraFinder Finder(params string[] exclude) => new()
    {
        SysClassRoot = _sys,
        DevRoot = _dev,
        ByIdRoot = _byId,
        Exclude = exclude,
        QueryCaps = path => _caps.GetValueOrDefault(path),
    };

    private static V4l2DeviceCaps Uvc(string card) => new(card, "uvcvideo", 0x04200001);   // captura + streaming
    private static V4l2DeviceCaps UvcMeta(string card) => new(card, "uvcvideo", 0x04A00000); // só metadados

    [Fact]
    public void KeepsCaptureNodes_DropsMetadataAndLoopback()
    {
        AddNode("video0", "HD Pro Webcam C920", "0", Uvc("HD Pro Webcam C920"));
        AddNode("video1", "HD Pro Webcam C920", "1", UvcMeta("HD Pro Webcam C920"));
        AddNode("video10", "Vision", "0", new V4l2DeviceCaps("Vision", V4l2DeviceCaps.LoopbackDriver, 0x05200003));

        var found = Finder().FindAll();

        var camera = Assert.Single(found);
        Assert.Equal("HD Pro Webcam C920", camera.Name);
        Assert.Equal(Path.Combine(_dev, "video0"), camera.DevicePath);
        Assert.Equal("uvcvideo", camera.Driver);
    }

    [Fact]
    public void UsesStableByIdLink_AndResolvesItBack()
    {
        AddNode("video2", "Integrated Camera", "0", Uvc("Integrated Camera"));
        var link = Path.Combine(_byId, "usb-Chicony_Integrated_Camera-video-index0");
        File.CreateSymbolicLink(link, "../../video2");
        File.CreateSymbolicLink(Path.Combine(_byId, "usb-Chicony_Integrated_Camera-video-index1"), "../../video2");

        var camera = Assert.Single(Finder().FindAll());

        Assert.Equal(link, camera.Id);
        Assert.Equal(Path.Combine(_dev, "video2"), V4l2CameraFinder.ResolveDevicePath(camera.Id));
    }

    [Fact]
    public void ExcludesVirtualCameraDevice_EvenWhenDriverIsUnknown()
    {
        AddNode("video0", "Webcam", "0", Uvc("Webcam"));
        AddNode("video10", "Vision", "0", null, deviceLink: "platform/v4l2loopback.0");
        AddNode("video11", "Other", "0", Uvc("Other"));

        var found = Finder(Path.Combine(_dev, "video11")).FindAll();

        Assert.Equal(["Webcam"], found.Select(f => f.Name));
    }

    [Fact]
    public void NoPermission_FallsBackToSysfs_FirstNodeOnly()
    {
        AddNode("video0", "USB Camera", "0", null);
        AddNode("video1", "USB Camera", "1", null);

        var camera = Assert.Single(Finder().FindAll());

        Assert.Equal("USB Camera", camera.Name);
        Assert.Equal(string.Empty, camera.Driver);
    }

    [Fact]
    public void TwoIdenticalWebcams_GetNodeInName_AndSortNumerically()
    {
        AddNode("video10", "USB Camera", "0", Uvc("USB Camera"));
        AddNode("video2", "USB Camera", "0", Uvc("USB Camera"));

        var found = Finder().FindAll();

        Assert.Equal(["USB Camera (video2)", "USB Camera (video10)"], found.Select(f => f.Name));
    }

    [Fact]
    public void MissingSysfs_ReturnsEmpty()
    {
        Assert.Empty(new V4l2CameraFinder { SysClassRoot = Path.Combine(_root, "nada") }.FindAll());
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}

/// <summary>As consultas por ioctl num arquivo que não é do V4L2 falham sem lançar exceção.</summary>
public class V4l2DeviceTests
{
    [Fact]
    public void NonV4l2Device_AnswersNothing()
    {
        Assert.Null(V4l2Device.TryQueryCaps("/dev/null"));
        Assert.Empty(V4l2Device.EnumerateModes("/dev/null"));
        Assert.False(V4l2Device.IsBusy("/dev/null"));
        Assert.Equal(0, V4l2Device.OpenError("/dev/null"));
        Assert.Equal(2, V4l2Device.OpenError("/dev/video-que-nao-existe")); // ENOENT
    }
}
