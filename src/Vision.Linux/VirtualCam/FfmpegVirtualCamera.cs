using System.Diagnostics;

using Vision.Core.Video;

namespace Vision.Linux.VirtualCam;

/// <summary>
/// Caminho de reserva: manda os quadros brutos (BGR24) para o ffmpeg, que converte e escreve no
/// dispositivo do v4l2loopback. Útil para comparar com a <see cref="V4l2LoopbackCamera"/> se algum app
/// não mostrar a imagem. Exige o ffmpeg instalado.
/// </summary>
public sealed class FfmpegVirtualCamera : PacedVirtualCamera
{
    private readonly Process _process;
    private readonly Stream _stdin;
    private readonly Queue<string> _stderrTail = new();

    /// <exception cref="VirtualCameraException">O ffmpeg não foi encontrado ou fechou logo ao abrir.</exception>
    public FfmpegVirtualCamera(string devicePath = V4l2LoopbackCamera.DefaultDevice)
        : this(["-f", "v4l2", "-pix_fmt", "yuv420p", devicePath], EnsureExists(devicePath))
    {
    }

    private static string EnsureExists(string devicePath) =>
        File.Exists(devicePath)
            ? devicePath
            : throw new VirtualCameraException(
                $"{devicePath} não existe. O módulo v4l2loopback está carregado? Rode:\n  {V4l2LoopbackCamera.ModprobeCommand}");

    /// <summary>Só para testes: argumentos de saída do ffmpeg à escolha (por exemplo, um arquivo).</summary>
    internal FfmpegVirtualCamera(IReadOnlyList<string> outputArgs, string label) : base(OutputFormat.BufferSize)
    {
        DevicePath = label;

        var info = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in new[]
                 {
                     "-hide_banner", "-loglevel", "error", "-nostdin",
                     "-f", "rawvideo", "-pix_fmt", "bgr24",
                     "-s", $"{OutputFormat.Width}x{OutputFormat.Height}",
                     "-r", $"{OutputFormat.FrameRate:0}", "-i", "-",
                 })
            info.ArgumentList.Add(arg);
        foreach (var arg in outputArgs)
            info.ArgumentList.Add(arg);

        try
        {
            _process = Process.Start(info) ?? throw new VirtualCameraException("Não consegui iniciar o ffmpeg.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new VirtualCameraException("ffmpeg não encontrado. Instale com: sudo apt install -y ffmpeg");
        }

        _process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (_stderrTail)
            {
                _stderrTail.Enqueue(e.Data);
                while (_stderrTail.Count > 5) _stderrTail.Dequeue();
            }
        };
        _process.BeginErrorReadLine();
        _stdin = _process.StandardInput.BaseStream;

        StartPacing();
    }

    public string DevicePath { get; }

    protected override void ConvertFrame(byte[] bgr, byte[] output) =>
        Buffer.BlockCopy(bgr, 0, output, 0, output.Length);

    protected override void WriteFrame(byte[] output)
    {
        if (_process.HasExited)
            throw new IOException($"O ffmpeg fechou (código {_process.ExitCode}). {LastErrors()}".TrimEnd());

        try
        {
            _stdin.Write(output, 0, output.Length);
            _stdin.Flush();
        }
        catch (IOException ex)
        {
            throw new IOException($"O ffmpeg parou de aceitar quadros: {ex.Message}. {LastErrors()}".TrimEnd(), ex);
        }
    }

    protected override void DisposeCore()
    {
        try
        {
            _stdin.Dispose(); // fim da entrada: o ffmpeg termina de escrever e sai
            if (!_process.WaitForExit(TimeSpan.FromSeconds(3)))
                _process.Kill();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
        }
        _process.Dispose();
    }

    private string LastErrors()
    {
        lock (_stderrTail)
            return string.Join(" | ", _stderrTail);
    }
}
