using System.Net;
using System.Net.Sockets;

using Vision.Core.Engine;
using Vision.Core.Settings;
using Vision.Core.Sources;
using Vision.Protocol.Frames;

using static Vision.Core.Tests.TestImages;

namespace Vision.Core.Tests;

public class VisionEngineTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // Porta 0 = porta livre qualquer; sem descoberta UDP para não brigar com um Vision rodando na máquina.
    private static readonly VisionEngineOptions TestOptions = new() { FramesPort = 0, EnableDiscovery = false };

    private static AppSettings Settings() => new() { MirrorCameras = false, MirrorPhone = false };

    [Fact]
    public async Task LocalSource_FramesReachVirtualCamera()
    {
        var source = new FakeVideoSource();
        var camera = new FakeVirtualCamera();
        using var engine = new VisionEngine(Settings(), _ => source, TestOptions);
        engine.Start(camera);

        await engine.SwitchSourceAsync(new VideoSourceItem("fake", "Fake", isPhone: false));

        Assert.True(source.Started);
        Assert.True(engine.IsSourceConnected);
        await WaitUntil(() => camera.NonBlackFrames > 0);

        // 640x480 entra em 960x720 centralizado; esquerda vermelha, direita azul.
        var frame = camera.LastFrame!;
        Assert.True(IsRed(frame, 400, 360));
        Assert.True(IsBlue(frame, 880, 360));
        Assert.True(engine.TakeStats().Frames > 0);
    }

    [Fact]
    public async Task LocalSource_Failure_SendsBlackFrameAndReportsDisconnected()
    {
        var source = new FakeVideoSource();
        var camera = new FakeVirtualCamera();
        using var engine = new VisionEngine(Settings(), _ => source, TestOptions);
        var statuses = new List<string>();
        engine.StatusChanged += s => { lock (statuses) statuses.Add(s); };
        engine.Start(camera);

        await engine.SwitchSourceAsync(new VideoSourceItem("fake", "Fake", isPhone: false));
        await WaitUntil(() => camera.NonBlackFrames > 0);

        source.SimulateFailure("desconectada");

        await WaitUntil(() => camera.LastFrame is { } f && IsAllBlack(f));
        Assert.False(engine.IsSourceConnected);
        lock (statuses)
            Assert.Contains(statuses, s => s.Contains("desconectada"));
    }

    [Fact]
    public async Task LocalSource_StartFailure_DisposesSourceAndKeepsOutputBlack()
    {
        var source = new FakeVideoSource(failOnStart: true);
        var camera = new FakeVirtualCamera();
        using var engine = new VisionEngine(Settings(), _ => source, TestOptions);
        var statuses = new List<string>();
        engine.StatusChanged += s => { lock (statuses) statuses.Add(s); };
        engine.Start(camera);

        await engine.SwitchSourceAsync(new VideoSourceItem("fake", "Fake", isPhone: false));

        Assert.True(source.Disposed);
        Assert.False(engine.IsSourceConnected);
        Assert.Equal(0, camera.NonBlackFrames);
        lock (statuses)
            Assert.Contains(statuses, s => s.Contains("câmera ocupada"));
    }

    [Fact]
    public async Task Phone_FramesOverTcp_ReachVirtualCamera_AndDisconnectSendsBlack()
    {
        var camera = new FakeVirtualCamera();
        using var engine = new VisionEngine(Settings(), _ => throw new InvalidOperationException(), TestOptions);
        engine.Start(camera);
        Assert.True(engine.Source.IsPhone);
        Assert.NotEqual(0, engine.FramesPort);

        var jpeg = SplitJpeg(1280, 720);
        using (var client = new TcpClient())
        {
            await client.ConnectAsync(IPAddress.Loopback, engine.FramesPort);
            var stream = client.GetStream();
            await WaitUntil(() => engine.IsSourceConnected);

            using var cts = new CancellationTokenSource(Timeout);
            uint number = 0;
            while (camera.NonBlackFrames == 0)
            {
                await FrameWriter.WriteFrameAsync(stream, number++, jpeg, ct: cts.Token);
                await Task.Delay(20, cts.Token);
            }

            var frame = camera.LastFrame!;
            Assert.True(IsRed(frame, 320, 360));
            Assert.True(IsBlue(frame, 960, 360));
            Assert.True(engine.TakeStats() is { IsPhone: true, Frames: > 0, Bytes: > 0 });
        }

        // O celular "some": a câmera virtual tem que ficar preta.
        await WaitUntil(() => !engine.IsSourceConnected && camera.LastFrame is { } f && IsAllBlack(f));
    }

    [Fact]
    public async Task Phone_WithDeviceRotation_IsRotated()
    {
        var camera = new FakeVirtualCamera();
        using var engine = new VisionEngine(Settings(), _ => throw new InvalidOperationException(), TestOptions);
        engine.Start(camera);

        var jpeg = SplitJpeg(800, 400);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, engine.FramesPort);
        var stream = client.GetStream();

        using var cts = new CancellationTokenSource(Timeout);
        uint number = 0;
        while (camera.NonBlackFrames == 0)
        {
            await FrameWriter.WriteFrameAsync(stream, number++, jpeg, rotation: 90, ct: cts.Token);
            await Task.Delay(20, cts.Token);
        }

        var frame = camera.LastFrame!;
        Assert.True(IsRed(frame, 640, 150));
        Assert.True(IsBlue(frame, 640, 570));
    }

    [Fact]
    public async Task SwitchingSource_StopsPreviousCamera_AndIgnoresPhoneWhileOnCamera()
    {
        var first = new FakeVideoSource();
        var camera = new FakeVirtualCamera();
        using var engine = new VisionEngine(Settings(), _ => first, TestOptions);
        engine.Start(camera);

        await engine.SwitchSourceAsync(new VideoSourceItem("fake", "Fake", isPhone: false));
        await WaitUntil(() => camera.NonBlackFrames > 0);

        await engine.SwitchSourceAsync(VideoSourceItem.Phone);

        Assert.True(first.Disposed);
        Assert.True(engine.Source.IsPhone);
        Assert.False(engine.IsSourceConnected);
        Assert.True(IsAllBlack(camera.LastFrame!));
    }

    [Fact]
    public void Dispose_DisposesVirtualCamera()
    {
        var camera = new FakeVirtualCamera();
        var engine = new VisionEngine(Settings(), _ => new FakeVideoSource(), TestOptions);
        engine.Start(camera);

        engine.Dispose();

        Assert.True(camera.Disposed);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("A condição não foi atingida a tempo.");
            await Task.Delay(10);
        }
    }
}
