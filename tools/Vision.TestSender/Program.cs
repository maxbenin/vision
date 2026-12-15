using System.Net.Sockets;

using Vision.Protocol;
using Vision.Protocol.Frames;

// Uso: Vision.TestSender <ip> <arquivo.jpg> [--port N]
// Manda o mesmo JPEG a ~30 quadros por segundo, como o app do celular faria.
var positional = new List<string>();
var port = Ports.Frames;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--port" && i + 1 < args.Length && int.TryParse(args[i + 1], out var p))
    {
        port = p;
        i++;
    }
    else
    {
        positional.Add(args[i]);
    }
}

if (positional.Count < 2)
{
    Console.WriteLine("Uso: Vision.TestSender <ip> <arquivo.jpg> [--port N]");
    return;
}

var jpeg = await File.ReadAllBytesAsync(positional[1]);

using var client = new TcpClient();
await client.ConnectAsync(positional[0], port);
await using var stream = client.GetStream();

Console.WriteLine($"Enviando quadros para {positional[0]}:{port} (Ctrl+C encerra)...");
uint number = 0;
while (true)
{
    await FrameWriter.WriteFrameAsync(stream, number++, jpeg);
    await Task.Delay(33); // cerca de 30 quadros por segundo
}
