using System.Globalization;
using System.Resources;
using TextScope.Core.Enums;
using TextScope.Core.Localization;
using TextScope.Core.Models;

namespace TextScope.Application.Localization;

/// <summary>
/// Localised user facing text for <see cref="AppErrorCode"/>. The resource file is
/// <c>ErrorMessages.resx</c>; adding <c>ErrorMessages.en.resx</c> or
/// <c>ErrorMessages.uk.resx</c> is enough to ship another language.
/// </summary>
public static class ErrorMessages
{
    private static readonly ResourceManager Manager = new(
        "TextScope.Application.Localization.ErrorMessages",
        typeof(ErrorMessages).Assembly);

    public static string For(AppErrorCode code, IReadOnlyList<object>? arguments = null,
        CultureInfo? culture = null)
    {
        var template = GetTemplate(code, culture);
        if (arguments is { Count: > 0 })
        {
            try
            {
                return string.Format(culture ?? AppCulture.Formatting, template, arguments.ToArray());
            }
            catch (FormatException)
            {
                return template;
            }
        }

        return template;
    }

    public static string ForException(Exception exception, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            TextScopeException textScope => For(textScope.Code, textScope.MessageArguments, culture),
            _ => For(AppErrorCode.Unknown, null, culture)
        };
    }

    private static string GetTemplate(AppErrorCode code, CultureInfo? culture)
    {
        var template = Manager.GetString(code.ToString(), culture ?? AppCulture.Ui);
        if (!string.IsNullOrEmpty(template))
        {
            return template;
        }

        template = Manager.GetString(code.ToString(), CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(template)
            ? Manager.GetString(nameof(AppErrorCode.Unknown), culture ?? AppCulture.Ui) ?? "Unknown error."
            : template;
    }
}
