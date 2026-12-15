using Avalonia.Data;
using Avalonia.Markup.Xaml;

using Vision.Core.Localization;

namespace Vision.App.Localization;

/// <summary>
/// <c>{loc:T Chave}</c> no AXAML: texto traduzido que muda sozinho quando o idioma muda,
/// como o <c>TExtension</c> do app WPF.
/// </summary>
public sealed class TExtension : MarkupExtension
{
    public TExtension()
    {
    }

    public TExtension(string key) => Key = key;

    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding($"[{Key}]") { Source = LocSource.Instance, Mode = BindingMode.OneWay };
}
