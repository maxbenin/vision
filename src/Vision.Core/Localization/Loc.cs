using System.Globalization;
using System.Resources;

namespace Vision.Core.Localization;

public sealed record LanguageInfo(string Code, string NativeName);

public static class Loc
{
    public const string Polish = "pl";
    public const string English = "en";
    private const string Chinese = "zh-Hans";

    public static IReadOnlyList<LanguageInfo> Languages { get; } =
    [
        new(Polish, "Polski"),
        new(English, "English"),
        new("fr", "Français"),
        new("de", "Deutsch"),
        new("es", "Español"),
        new("pt", "Português"),
        new("it", "Italiano"),
        new("cs", "Čeština"),
        new("tr", "Türkçe"),
        new("ja", "日本語"),
        new(Chinese, "简体中文"),
    ];

    private static readonly ResourceManager Resources = new("Vision.Core.Localization.Strings", typeof(Loc).Assembly);
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    public static CultureInfo Culture { get; private set; } = CultureInfo.CurrentUICulture;

    public static event Action? LanguageChanged;

    public static void Initialize(string? language) => Apply(language);

    public static void SetLanguage(string? language)
    {
        if (Apply(language))
        {
            LocSource.Instance.Refresh();
            LanguageChanged?.Invoke();
        }
    }

    public static string T(string key) => Resources.GetString(key, Culture) ?? key;

    public static string T(string key, params object?[] args) => string.Format(Culture, T(key), args);

    private static bool Apply(string? language)
    {
        var culture = CultureInfo.GetCultureInfo(Resolve(language));
        if (Equals(culture, Culture)) return false;

        Culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        return true;
    }

    internal static string Resolve(string? language)
    {
        if (language is not null && Languages.Any(l => l.Code == language))
            return language;

        // "pt-BR", "de_DE"... valem pelo idioma (o vision-cli recebe isso em --lang).
        if (language is not null && TryTwoLetter(language.Replace('_', '-')) is { } given)
        {
            if (given == "zh") return Chinese;
            if (Languages.Any(l => l.Code == given)) return given;
        }

        var system = SystemCulture.TwoLetterISOLanguageName;
        if (system == "zh")
            return Chinese;

        return Languages.Any(l => l.Code == system) ? system : English;
    }

    private static string? TryTwoLetter(string name)
    {
        try
        {
            return CultureInfo.GetCultureInfo(name).TwoLetterISOLanguageName;
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
