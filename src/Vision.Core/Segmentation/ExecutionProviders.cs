using System.Runtime.InteropServices;

using Microsoft.ML.OnnxRuntime;

namespace Vision.Core.Segmentation;

/// <summary>
/// Provedores de execução do ONNX Runtime para a GPU no Linux.
/// </summary>
public static class ExecutionProviders
{
    /// <summary>
    /// Bibliotecas que o CUDA do ONNX Runtime 1.32 carrega: o driver NVIDIA, o CUDA 13 e o cuDNN 9.
    /// </summary>
    internal static readonly string[] CudaLibraries =
    [
        "libcuda.so.1",
        "libcudart.so.13",
        "libcublasLt.so.13",
        "libcublas.so.13",
        "libcurand.so.10",
        "libcudnn.so.9",
    ];

    /// <summary>
    /// CUDA na GPU 0. Exige o pacote nativo Microsoft.ML.OnnxRuntime.Gpu.Linux no app
    /// e o driver NVIDIA, o CUDA 13 e o cuDNN 9 instalados; sem isso o
    /// <see cref="BackgroundMatter"/> volta para a CPU e diz qual biblioteca faltou.
    /// </summary>
    public static void Cuda(SessionOptions options)
    {
        // Confere antes, para dar um motivo claro em vez do erro genérico do ONNX Runtime.
        if (FindMissing(CudaLibraries, NativeLibrary.TryLoad) is { } missing)
            throw new DllNotFoundException($"{missing} not found (NVIDIA driver, CUDA 13 and cuDNN 9 are required)");

        options.AppendExecutionProvider_CUDA(0);
    }

    internal delegate bool TryLoad(string name, out IntPtr handle);

    internal static string? FindMissing(IEnumerable<string> libraries, TryLoad tryLoad)
    {
        foreach (var library in libraries)
        {
            if (!tryLoad(library, out var handle))
                return library;
            NativeLibrary.Free(handle);
        }
        return null;
    }
}
