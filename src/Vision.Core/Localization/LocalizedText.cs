using CommunityToolkit.Mvvm.ComponentModel;

namespace Vision.Core.Localization;

public class LocalizedText : ObservableObject
{
    private readonly Func<string> _name;

    public LocalizedText(Func<string> name)
    {
        _name = name;
        Loc.LanguageChanged += () => OnPropertyChanged(string.Empty);
    }

    public string Name => _name();

    public override string ToString() => Name;
}
