using System.Net;
using System.Net.Sockets;

using Vision.Core.Engine;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Linux.VirtualCam;
using Vision.Protocol.Frames;

using static Vision.Linux.Tests.TestFrames;

namespace Vision.Linux.Tests;

/// <summary>
/// O caminho da fase 2 inteiro, menos o módulo do kernel: um "celular" manda JPEG pela rede,
/// o VisionEngine compõe e a câmera v4l2loopback escreve I420 (aqui, num arquivo comum).
/// </summary>
public class EndToEndTests
{
    [Fact]
    public async Task PhoneFrames_ReachV4l2Output_AndGoBlackOnDisconnect()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var file = File.OpenHandle(path, FileMode.Truncate, FileAccess.ReadWrite);
            var camera = new V4l2LoopbackCamera(V4l2LoopbackCameraTests.DangerousFd(file), path);
            using var engine = new VisionEngine(
                new AppSettings { MirrorPhone = false },
                _ => throw new NotSupportedException(),
                new VisionEngineOptions { FramesPort = 0, EnableDiscovery = false });
            engine.Start(camera);
            await engine.SwitchSourceAsync(VideoSourceItem.Phone);

            var jpeg = RedJpeg();
            using (var phone = new TcpClient())
            {
                await phone.ConnectAsync(IPAddress.Loopback, engine.FramesPort);
                var stream = phone.GetStream();
                uint n = 0;
                while (camera.FramesSent < 5)
                {
                    await FrameWriter.WriteFrameAsync(stream, n++, jpeg);
                    await Task.Delay(33);
                }
                await Task.Delay(150);
                Assert.True(engine.IsSourceConnected);
                Assert.InRange(CenterYuv(LastFrame(path)).Y, 78, 86); // vermelho no centro
            }

            await WaitUntil(() => !engine.IsSourceConnected);
            await Task.Delay(150);
            Assert.Equal((16, 128, 128), CenterYuv(LastFrame(path))); // preto sem fonte
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] LastFrame(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var frames = stream.Length / I420Size;
        Assert.True(frames > 0);
        var buffer = new byte[I420Size];
        stream.Position = (frames - 1) * I420Size;
        stream.ReadExactly(buffer);
        return buffer;
    }
}
