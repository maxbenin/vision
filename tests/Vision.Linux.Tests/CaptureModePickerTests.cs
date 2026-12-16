using Vision.Linux.Sources;

namespace Vision.Linux.Tests;

public class CaptureModePickerTests
{
    private static CaptureMode Mjpg(int w, int h, double fps) => new(CaptureMode.Mjpg, w, h, fps);
    private static CaptureMode Yuyv(int w, int h, double fps) => new(CaptureMode.Yuyv, w, h, fps);

    [Fact]
    public void TypicalUsbWebcam_PicksMjpg720p30()
    {
        // Como uma C920: YUYV só chega a 10 fps em 720p; MJPG chega a 30.
        var modes = new[]
        {
            Yuyv(640, 480, 30), Yuyv(1280, 720, 10), Yuyv(1920, 1080, 5),
            Mjpg(640, 480, 30), Mjpg(1280, 720, 30), Mjpg(1920, 1080, 30),
        };
        Assert.Equal(Mjpg(1280, 720, 30), CaptureModePicker.Pick(modes));
    }

    [Fact]
    public void SameSizeAndFps_PrefersMjpg()
    {
        Assert.Equal(Mjpg(1280, 720, 30), CaptureModePicker.Pick([Yuyv(1280, 720, 30), Mjpg(1280, 720, 30)]));
    }

    [Fact]
    public void OnlyYuyv_PicksClosestTo720pWithAtLeast25Fps()
    {
        Assert.Equal(Yuyv(640, 480, 30), CaptureModePicker.Pick([Yuyv(640, 480, 30), Yuyv(1280, 720, 10)]));
    }

    [Fact]
    public void NothingReaches25Fps_PicksMostFluid()
    {
        Assert.Equal(Yuyv(640, 480, 15), CaptureModePicker.Pick([Yuyv(1280, 720, 7.5), Yuyv(640, 480, 15)]));
    }

    [Fact]
    public void IgnoresWiderThan1920AndUnknownFormats()
    {
        var h264 = new CaptureMode(CaptureMode.FourCc('H', '2', '6', '4'), 1280, 720, 30);
        Assert.Equal(Mjpg(1920, 1080, 30), CaptureModePicker.Pick([h264, Mjpg(3840, 2160, 30), Mjpg(1920, 1080, 30)]));
        Assert.Null(CaptureModePicker.Pick([h264]));
    }

    [Fact]
    public void FourCcText_RoundTrips()
    {
        Assert.Equal("MJPG", Mjpg(1, 1, 1).FourCcText);
        Assert.Equal("YUYV 1280x720 a 30 fps", Yuyv(1280, 720, 30).ToString());
    }
}
