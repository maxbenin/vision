using Microsoft.Win32.SafeHandles;

using Vision.Linux.VirtualCam;

using static Vision.Linux.Tests.TestFrames;

namespace Vision.Linux.Tests;

public class V4l2LoopbackCameraTests
{
    [Fact]
    public void MissingDevice_ExplainsHowToLoadModule()
    {
        var ex = Assert.Throws<VirtualCameraException>(() => new V4l2LoopbackCamera("/dev/vision-nao-existe"));
        Assert.Contains("modprobe v4l2loopback", ex.Message);
    }

    [Fact]
    public void RegularFile_IsRejectedAsNotAVideoDevice()
    {
        var path = Path.GetTempFileName();
        try
        {
            var ex = Assert.Throws<VirtualCameraException>(() => new V4l2LoopbackCamera(path));
            Assert.Contains("não é um dispositivo de vídeo", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task WritesBlackFirst_ThenLatestFrame_AsWholeI420Frames()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var file = File.OpenHandle(path, FileMode.Truncate, FileAccess.Write))
            using (var camera = new V4l2LoopbackCamera(DangerousFd(file), path))
            {
                await WaitUntil(() => camera.FramesWritten >= 2);
                camera.Send(Solid(0, 0, 255));
                var after = camera.FramesWritten;
                await WaitUntil(() => camera.FramesWritten >= after + 2);
            }

            var bytes = await File.ReadAllBytesAsync(path);
            Assert.True(bytes.Length >= 4 * I420Size);
            Assert.Equal(0, bytes.Length % I420Size);

            var first = CenterYuv(bytes.AsSpan(0, I420Size));
            Assert.Equal((16, 128, 128), first); // preto antes de qualquer fonte

            var last = CenterYuv(bytes.AsSpan(bytes.Length - I420Size));
            Assert.InRange(last.Y, 80, 84);      // vermelho
            Assert.InRange(last.V, 238, 242);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Pacing_RepeatsLastFrameAtAboutThirtyPerSecond()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var file = File.OpenHandle(path, FileMode.Truncate, FileAccess.Write);
            using var camera = new V4l2LoopbackCamera(DangerousFd(file), path);

            await Task.Delay(300);
            var start = camera.FramesWritten;
            await Task.Delay(2000);
            var perSecond = (camera.FramesWritten - start) / 2.0;

            // Margem larga para máquinas de CI carregadas; o alvo é 30.
            Assert.InRange(perSecond, 20, 36);
            Assert.Equal(0, camera.FramesSent);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Send_RejectsFrameOfWrongSize()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var file = File.OpenHandle(path, FileMode.Truncate, FileAccess.Write);
            using var camera = new V4l2LoopbackCamera(DangerousFd(file), path);
            Assert.Throws<ArgumentException>(() => camera.Send(new byte[100]));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task IsConnected_IsTrueWhileAnotherProcessHasTheDeviceOpen()
    {
        var path = Path.GetTempFileName();
        try
        {
            // Só esta câmera abriu o arquivo: ninguém lendo.
            using (var file = File.OpenHandle(path, FileMode.Truncate, FileAccess.Write))
            using (var alone = new V4l2LoopbackCamera(DangerousFd(file), path))
                Assert.False(alone.IsConnected);

            // Um "leitor" em outro processo, como um navegador abrindo a câmera.
            using var reader = System.Diagnostics.Process.Start("/bin/sh", ["-c", "exec 3<\"$0\"; sleep 30", path]);
            await Task.Delay(300);
            try
            {
                using var file2 = File.OpenHandle(path, FileMode.Open, FileAccess.Write);
                using var camera = new V4l2LoopbackCamera(DangerousFd(file2), path);
                Assert.True(camera.IsConnected);
            }
            finally
            {
                reader.Kill();
                await reader.WaitForExitAsync();
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Entrega o descritor do arquivo para a câmera, que o fecha no Dispose.
    /// O SafeFileHandle deixa de ser dono para não fechar o mesmo descritor duas vezes.
    /// </summary>
    internal static int DangerousFd(SafeFileHandle handle)
    {
        var fd = (int)handle.DangerousGetHandle();
        handle.SetHandleAsInvalid();
        return fd;
    }
}
