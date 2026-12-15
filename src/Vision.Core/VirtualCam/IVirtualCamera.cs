namespace Vision.Core.VirtualCam;

/// <summary>
/// Câmera virtual que recebe os quadros prontos do pipeline e os oferece a outros apps
/// (Softcam/DirectShow no Windows; v4l2loopback no Linux, na fase 2).
/// </summary>
public interface IVirtualCamera : IDisposable
{
    /// <summary>
    /// Envia um quadro de <see cref="Video.OutputFormat.Width"/> x <see cref="Video.OutputFormat.Height"/>
    /// em BGR24 (<see cref="Video.OutputFormat.BufferSize"/> bytes).
    /// </summary>
    void Send(byte[] bgrFrame);

    /// <summary>Indica se algum app está lendo a câmera agora. Pode lançar <see cref="NotSupportedException"/>.</summary>
    bool IsConnected { get; }
}
