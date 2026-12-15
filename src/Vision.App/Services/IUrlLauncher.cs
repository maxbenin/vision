using System.Diagnostics;

namespace Vision.App.Services;

/// <summary>Abre um endereço no navegador padrão.</summary>
public interface IUrlLauncher
{
    void Open(string url);
}

/// <summary>Usa o <c>xdg-open</c> do sistema (o .NET chama ele com UseShellExecute no Linux).</summary>
public sealed class SystemUrlLauncher : IUrlLauncher
{
    public void Open(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Sem xdg-open (instalação mínima): não há o que fazer além de ignorar.
        }
    }
}
