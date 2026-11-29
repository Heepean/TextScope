using System.Globalization;

namespace TextScope.Core.Localization;

/// <summary>
/// Application wide culture used for resource lookups and formatting.
/// <para>
/// The resource accessors of every layer read <see cref="Ui"/> explicitly instead of
/// <see cref="CultureInfo.CurrentUICulture"/>. WPF changes the culture of the UI thread while it
/// parses BAML, which would otherwise make some lookups fall back to the neutral resources and
/// produce a half translated window.
/// </para>
/// </summary>
public static class AppCulture
{
    /// <summary>Culture used for resource lookups.</summary>
    public static CultureInfo Ui { get; set; } = CultureInfo.CurrentUICulture;

    /// <summary>Culture used for numbers, dates and messages.</summary>
    public static CultureInfo Formatting { get; set; } = CultureInfo.CurrentCulture;


    /// <summary>Sets both cultures and the thread defaults.</summary>
    public static void Set(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        Ui = culture;
        Formatting = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
    }
}
