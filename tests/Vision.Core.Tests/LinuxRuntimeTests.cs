using Vision.Core.Localization;
using Vision.Core.Segmentation;

namespace Vision.Core.Tests;

public sealed class LinuxRuntimeTests
{
    [Theory]
    [InlineData("pt", "pt")]
    [InlineData("pt-BR", "pt")]
    [InlineData("pt_BR", "pt")]
    [InlineData("de-AT", "de")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("pl", "pl")]
    public void Language_AcceptsRegionalCodes(string given, string expected) =>
        Assert.Equal(expected, Loc.Resolve(given));

    [Fact]
    public void CudaProbe_NamesTheFirstMissingLibrary()
    {
        var present = new HashSet<string> { "libcuda.so.1", "libcudart.so.13" };
        bool TryLoad(string name, out IntPtr handle)
        {
            handle = IntPtr.Zero;
            return present.Contains(name);
        }

        Assert.Equal("libcublasLt.so.13", ExecutionProviders.FindMissing(ExecutionProviders.CudaLibraries, TryLoad));

        present.UnionWith(ExecutionProviders.CudaLibraries);
        Assert.Null(ExecutionProviders.FindMissing(ExecutionProviders.CudaLibraries, TryLoad));
    }

    [Fact]
    public void Cuda_WithoutTheLibraries_FallsBackToCpuWithAReason()
    {
        // Este teste usa o pacote de CPU; numa máquina com CUDA 13 e cuDNN 9 ele não se aplica.
        if (ExecutionProviders.FindMissing(ExecutionProviders.CudaLibraries, System.Runtime.InteropServices.NativeLibrary.TryLoad) is null)
            return;

        using var matter = BackgroundMatter.CreateDefault(useGpu: true);

        Assert.Equal("CPU", matter.Provider);
        Assert.Contains("not found", matter.ProviderError);
    }
}
