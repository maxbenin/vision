using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

using Vision.Protocol.Frames;
using Vision.Core.Localization;

namespace Vision.Core.Networking;

public sealed class FrameReceiver(int requestedPort) : IDisposable
{
    private readonly int _requestedPort = requestedPort;
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;

    public event Action<byte[], int>? FrameReceived;
    public event Action<string>? StatusChanged;
    public event Action? Connected;
    public event Action? Disconnected;

    /// <summary>Porta TCP em uso depois de <see cref="Start"/> (útil quando a porta pedida é 0).</summary>
    public int Port { get; private set; } = requestedPort;

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Any, _requestedPort);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
        StatusChanged?.Invoke(Loc.T("Phone.WaitingPort", Port));
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var client = await _listener!.AcceptTcpClientAsync(ct);
                client.NoDelay = true;
                StatusChanged?.Invoke(Loc.T("Phone.Connected", client.Client.RemoteEndPoint));
                Connected?.Invoke();

                try
                {
                    await ReceiveLoopAsync(client.GetStream(), ct);
                    StatusChanged?.Invoke(Loc.T("Phone.Disconnected"));
                }
                finally
                {
                    Disconnected?.Invoke();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or SocketException)
            {
                StatusChanged?.Invoke(Loc.T("Phone.Error", ex.Message));
            }
        }
    }

    private async Task ReceiveLoopAsync(Stream stream, CancellationToken ct)
    {
        while (await FrameReader.ReadFrameAsync(stream, ct) is { } frame)
            FrameReceived?.Invoke(frame.Payload, frame.Header.Rotation);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener?.Stop();
        _cts.Dispose();
    }
}