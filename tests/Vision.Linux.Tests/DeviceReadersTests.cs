using Vision.Linux.VirtualCam;

namespace Vision.Linux.Tests;

public class DeviceReadersTests : IDisposable
{
    private readonly string _proc = Directory.CreateTempSubdirectory("vision-proc-").FullName;

    public void Dispose() => Directory.Delete(_proc, recursive: true);

    private void AddFd(int pid, int fd, string target)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_proc, pid.ToString(), "fd"));
        File.CreateSymbolicLink(Path.Combine(dir.FullName, fd.ToString()), target);
    }

    [Fact]
    public void FindsAnotherProcessWithTheDeviceOpen()
    {
        AddFd(100, 3, "/dev/video10");
        AddFd(200, 7, "/dev/video0");
        Assert.True(DeviceReaders.IsOpenByAnotherProcess("/dev/video10", _proc, selfPid: 100 + 1));
    }

    [Fact]
    public void IgnoresItselfAndOtherDevices()
    {
        AddFd(100, 3, "/dev/video10");
        AddFd(200, 7, "/dev/video0");
        AddFd(300, 1, "socket:[1234]");
        Directory.CreateDirectory(Path.Combine(_proc, "self", "fd"));
        Assert.False(DeviceReaders.IsOpenByAnotherProcess("/dev/video10", _proc, selfPid: 100));
    }

    [Fact]
    public void ProcessWithoutReadableFdFolder_IsSkipped()
    {
        Directory.CreateDirectory(Path.Combine(_proc, "400"));
        Assert.False(DeviceReaders.IsOpenByAnotherProcess("/dev/video10", _proc, selfPid: 1));
    }

    [Fact]
    public void MissingProcRoot_MeansNoReaders() =>
        Assert.False(DeviceReaders.IsOpenByAnotherProcess("/dev/video10", Path.Combine(_proc, "nada"), selfPid: 1));
}
