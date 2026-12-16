namespace Vision.App.Services;

/// <summary>Escolha de arquivo; separada da janela para os testes trocarem por uma resposta fixa.</summary>
public interface IFilePickerService
{
    /// <returns>Caminho local do arquivo, ou nulo se a pessoa cancelou.</returns>
    Task<string?> PickFileAsync(string title, string filterName, IReadOnlyList<string> patterns);
}
