using System.Globalization;
using TextScope.Core.Enums;

namespace TextScope.App.Localization;

/// <summary>
/// Applies the interface language. The resources are resolved through
/// <see cref="Strings"/> and <c>ErrorMessages</c>, so switching the culture is enough to change
/// every visible text without touching a view model.
/// </summary>
public static class UiCulture
{
    private static readonly CultureInfo Russian = new("ru-RU");
    private static readonly CultureInfo Ukrainian = new("uk-UA");

    /// <summary>Language that is actually active after <see cref="Apply"/>.</summary>
    public static UiLanguage Language { get; private set; } = UiLanguage.System;

    /// <summary>
    /// Applies the requested language. <see cref="UiLanguage.System"/> keeps the Windows
    /// display language when it is Russian or Ukrainian, and falls back to Russian otherwise
    /// (the neutral resources contain Russian text).
    /// </summary>
    public static void Apply(UiLanguage language)
    {
        Language = language;
        var culture = language switch
        {
            UiLanguage.Ukrainian => Ukrainian,
            UiLanguage.Russian => Russian,
            _ => ResolveSystemCulture()
        };

        Core.Localization.AppCulture.Set(culture);

        /* Keep the WPF default language in sync so date/number formatting in XAML follows too. */
        System.Windows.FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(System.Windows.FrameworkElement),
            new System.Windows.FrameworkPropertyMetadata(
                System.Windows.Markup.XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
    }

    private static CultureInfo ResolveSystemCulture()
    {
        var system = CultureInfo.InstalledUICulture;
        if (system.TwoLetterISOLanguageName.Equals("uk", StringComparison.OrdinalIgnoreCase))
        {
            return Ukrainian;
        }

        return Russian;
    }
}
