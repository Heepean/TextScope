using System.Globalization;
using TextScope.Core.Localization;
using System.Resources;

namespace TextScope.Infrastructure.Localization;

/// <summary>
/// Localised labels of the TXT report. The neutral resource is Russian; Ukrainian lives in
/// ReportStrings.uk.resx and is picked automatically from the current UI culture.
/// </summary>
public static class ReportStrings
{
    private static readonly ResourceManager Manager = new(
        "TextScope.Infrastructure.Localization.ReportStrings", typeof(ReportStrings).Assembly);

    public static string Get(string key) =>
        Manager.GetString(key, AppCulture.Ui) ?? key;

    public static string Format(string key, params object[] arguments)
    {
        var template = Get(key);
        try
        {
            return string.Format(AppCulture.Formatting, template, arguments);
        }
        catch (FormatException)
        {
            return template;
        }
    }
}
