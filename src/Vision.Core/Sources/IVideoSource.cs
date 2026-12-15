namespace Vision.Core.Sources;

/// <summary>Formato dos pixels de um quadro entregue por uma <see cref="IVideoSource"/>.</summary>
public enum PixelFormat
{
    /// <summary>3 bytes por pixel, ordem B, G, R (formato nativo do OpenCV).</summary>
    Bgr24,

    /// <summary>4 bytes por pixel, ordem B, G, R, A (o que o MediaCapture do Windows entrega).</summary>
    Bgra32,
}

/// <summary>
/// Um quadro bruto. <see cref="Data"/> pode ser reaproveitado pela fonte no quadro seguinte,
/// então quem recebe deve copiar o que precisar antes de devolver o controle.
/// </summary>
public readonly record struct VideoFrame(byte[] Data, int Width, int Height, PixelFormat Format)
{
    public int BytesPerPixel => Format == PixelFormat.Bgra32 ? 4 : 3;
}

/// <summary>
/// Fonte de vídeo local (webcam). O celular não passa por aqui: ele chega pela rede,
/// pelo <see cref="Networking.FrameReceiver"/>. Cada sistema tem sua implementação
/// (MediaCapture no Windows; V4L2 no Linux, na fase 3).
/// </summary>
public interface IVideoSource : IAsyncDisposable
{
    /// <summary>Disparado numa thread da fonte a cada quadro capturado.</summary>
    event Action<VideoFrame>? FrameArrived;

    /// <summary>Disparado quando a fonte para sozinha (câmera desconectada, em uso etc.), com a mensagem já traduzida.</summary>
    event Action<string>? Failed;

    /// <summary>Abre o dispositivo e começa a entregar quadros. Lança exceção se não conseguir.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);
}
