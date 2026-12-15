using System.Diagnostics;

using Vision.Core.Video;
using Vision.Core.VirtualCam;

namespace Vision.Linux.VirtualCam;

/// <summary>
/// Base das câmeras virtuais do Linux. Guarda o último quadro e o escreve num ritmo fixo
/// (30 por segundo), numa thread própria, como a Softcam faz no Windows.
/// </summary>
/// <remarks>
/// O ritmo fixo resolve três coisas: os apps leem um vídeo estável mesmo quando o celular oscila;
/// o quadro preto continua saindo enquanto não há fonte (o Chrome não congela nem perde a câmera);
/// e com <c>exclusive_caps=1</c> o dispositivo já aparece nos apps assim que o Vision abre.
/// </remarks>
public abstract class PacedVirtualCamera : IVirtualCamera
{
    private readonly Lock _lock = new();
    private readonly ManualResetEventSlim _stop = new(false);
    private readonly byte[] _pending;
    private readonly byte[] _writing;
    private readonly TimeSpan _period;
    private Thread? _thread;
    private long _framesSent;
    private long _framesWritten;
    private int _failureReported;
    private bool _disposed;

    protected PacedVirtualCamera(int outputFrameSize, double frameRate = OutputFormat.FrameRate)
    {
        _pending = new byte[outputFrameSize];
        _writing = new byte[outputFrameSize];
        _period = TimeSpan.FromSeconds(1.0 / frameRate);
    }

    /// <summary>Quadros recebidos do pipeline por <see cref="Send"/>.</summary>
    public long FramesSent => Interlocked.Read(ref _framesSent);

    /// <summary>Quadros escritos de fato no dispositivo (inclui repetições e o quadro preto).</summary>
    public long FramesWritten => Interlocked.Read(ref _framesWritten);

    /// <summary>
    /// A escrita falhou (a primeira falha de uma sequência). Disparado na thread de escrita;
    /// a câmera continua tentando no ritmo normal.
    /// </summary>
    public event Action<string>? Failed;

    /// <summary>A escrita voltou a funcionar depois de um <see cref="Failed"/>.</summary>
    public event Action? Recovered;

    /// <summary>Por padrão não sabe dizer; <see cref="V4l2LoopbackCamera"/> descobre por /proc.</summary>
    public virtual bool IsConnected => throw new NotSupportedException();

    public void Send(byte[] bgrFrame)
    {
        if (bgrFrame.Length != OutputFormat.BufferSize)
            throw new ArgumentException($"O quadro precisa ter {OutputFormat.BufferSize} bytes (1280x720 BGR24).", nameof(bgrFrame));

        lock (_lock)
        {
            if (_disposed) return;
            ConvertFrame(bgrFrame, _pending);
        }
        Interlocked.Increment(ref _framesSent);
    }

    /// <summary>Converte um quadro BGR24 de 1280x720 para o formato de saída.</summary>
    protected abstract void ConvertFrame(byte[] bgr, byte[] output);

    /// <summary>Escreve um quadro já convertido. Chamado só pela thread de escrita.</summary>
    protected abstract void WriteFrame(byte[] output);

    /// <summary>Libera o dispositivo, depois que a thread de escrita parou.</summary>
    protected virtual void DisposeCore() { }

    /// <summary>Prepara o quadro preto e liga a thread de escrita. As classes filhas chamam no fim do construtor.</summary>
    protected void StartPacing()
    {
        ConvertFrame(new byte[OutputFormat.BufferSize], _pending);
        _thread = new Thread(PaceLoop) { IsBackground = true, Name = "Vision virtual camera" };
        _thread.Start();
    }

    private void PaceLoop()
    {
        var clock = Stopwatch.StartNew();
        var next = clock.Elapsed;

        while (!_stop.IsSet)
        {
            lock (_lock)
                Buffer.BlockCopy(_pending, 0, _writing, 0, _writing.Length);

            try
            {
                WriteFrame(_writing);
                Interlocked.Increment(ref _framesWritten);
                if (Interlocked.Exchange(ref _failureReported, 0) == 1)
                    Recovered?.Invoke();
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
            {
                if (Interlocked.Exchange(ref _failureReported, 1) == 0)
                    Failed?.Invoke(ex.Message);
            }

            next += _period;
            var wait = next - clock.Elapsed;
            if (wait > TimeSpan.Zero)
                _stop.Wait(wait);
            else if (wait < -_period)
                next = clock.Elapsed; // atrasou mais de um quadro: recomeça o ritmo em vez de correr atrás
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
        }

        _stop.Set();
        _thread?.Join(TimeSpan.FromSeconds(2));
        DisposeCore();
        _stop.Dispose();
        GC.SuppressFinalize(this);
    }
}
