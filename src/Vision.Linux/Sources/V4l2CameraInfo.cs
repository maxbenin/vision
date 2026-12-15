namespace Vision.Linux.Sources;

/// <summary>Uma webcam encontrada no sistema.</summary>
/// <param name="Id">
/// Identificador estável: o link em <c>/dev/v4l/by-id</c> quando existe (não muda ao replugar a webcam
/// em outra porta USB), senão o próprio nó <c>/dev/videoN</c>.
/// </param>
/// <param name="DevicePath">Nó atual, por exemplo <c>/dev/video0</c>.</param>
/// <param name="Name">Nome que o driver informa, com o nó entre parênteses quando dois nomes se repetem.</param>
/// <param name="Driver">Driver do kernel, por exemplo <c>uvcvideo</c>.</param>
public sealed record V4l2CameraInfo(string Id, string DevicePath, string Name, string Driver);
