using Vision.Linux.VirtualCam;

using static Vision.Linux.Tests.TestFrames;

namespace Vision.Linux.Tests;

public class FfmpegVirtualCameraTests
{
    private static bool HasFfmpeg() =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, "ffmpeg")));

    [Fact]
    public async Task PipesFramesThroughFfmpeg()
    {
        // O ffmpeg não vem na imagem do CI; quando falta, o teste não tem o que conferir.
        if (!HasFfmpeg()) return;

        var path = Path.Combine(Path.GetTempPath(), $"vision-ffmpeg-{Guid.NewGuid():N}.yuv");
        try
        {
            using (var camera = new FfmpegVirtualCamera(["-y", "-f", "rawvideo", "-pix_fmt", "yuv420p", path], path))
            {
                camera.Send(Solid(0, 0, 255));
                await WaitUntil(() => camera.FramesWritten >= 10);
            }

            var bytes = await File.ReadAllBytesAsync(path);
            Assert.True(bytes.Length >= 5 * I420Size);
            Assert.Equal(0, bytes.Length % I420Size);
            Assert.InRange(CenterYuv(bytes.AsSpan(bytes.Length - I420Size)).Y, 78, 86);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
