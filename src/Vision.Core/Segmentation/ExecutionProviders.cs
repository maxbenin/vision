using Microsoft.ML.OnnxRuntime;

namespace Vision.Core.Segmentation;

/// <summary>
/// Provedores de execução do ONNX Runtime que funcionam fora do Windows.
/// O DirectML continua no app do Windows, que é quem traz o pacote nativo dele.
/// </summary>
public static class ExecutionProviders
{
    /// <summary>
    /// CUDA na GPU 0. Exige o pacote nativo Microsoft.ML.OnnxRuntime.Gpu.Linux no app
    /// e o CUDA/cuDNN instalados; sem isso o <see cref="BackgroundMatter"/> volta para a CPU.
    /// </summary>
    public static void Cuda(SessionOptions options) => options.AppendExecutionProvider_CUDA(0);
}
