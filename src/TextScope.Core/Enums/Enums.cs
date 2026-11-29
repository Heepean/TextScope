namespace TextScope.Core.Enums;

public enum AppTheme
{
    Light = 0,
    Dark = 1
}

public enum TextEncodingKind
{
    Utf8NoBom = 0,
    Utf8Bom = 1,
    Utf16Le = 2,
    Utf16Be = 3
}

/// <summary>Encoding the user picked when the file has no BOM and is not valid UTF-8.</summary>
public enum TextEncodingChoice
{
    Utf8WithReplacement = 0,
    Utf16Le = 1,
    Utf16Be = 2,
    Ansi = 3
}

public enum StopWordLanguage
{
    None = 0,
    English = 1,
    Ukrainian = 2,
    Russian = 3,
    German = 4,
    French = 5,
    Spanish = 6
}

/// <summary>Interface language. System follows the Windows display language.</summary>
public enum UiLanguage
{
    System = 0,
    Russian = 1,
    Ukrainian = 2
}

public enum CsvDelimiter
{
    Comma = 0,
    Semicolon = 1
}

public enum SearchMatchMode
{
    WholeWord = 0,
    Substring = 1
}

public enum ExportFormat
{
    Txt = 0,
    Csv = 1
}

/// <summary>
/// Stable, localisable error identifiers. The user facing text lives in the application
/// resource files, the diagnostic text goes to the log file only.
/// </summary>
public enum AppErrorCode
{
    Unknown = 0,
    FileNotFound = 1,
    AccessDenied = 2,
    FileInUse = 3,
    EncodingUndetectable = 4,
    DocumentTooLarge = 5,
    DocumentEmpty = 6,
    NativeLibraryMissing = 7,
    NativeApiIncompatible = 8,
    NativeInvalidArgument = 9,
    NativeInvalidUtf8 = 10,
    NativeInvalidOptions = 11,
    NativeInternalError = 12,
    NativeOutOfMemory = 13,
    SaveFailed = 14,
    LoadFailed = 15,
    ExportFailed = 16,
    HistorySaveFailed = 17,
    SettingsSaveFailed = 18,
    SettingsCorrupted = 19,
    HistoryCorrupted = 20,
    OutOfMemory = 21,
    OperationCancelled = 22,
    StopWordsLoadFailed = 23,
    AnalysisInProgress = 24
}

public static class StopWordLanguages
{
    public static string ToCode(StopWordLanguage language) => language switch
    {
        StopWordLanguage.English => "en",
        StopWordLanguage.Ukrainian => "uk",
        StopWordLanguage.Russian => "ru",
        StopWordLanguage.German => "de",
        StopWordLanguage.French => "fr",
        StopWordLanguage.Spanish => "es",
        _ => "none"
    };

    public static StopWordLanguage FromCode(string? code) => code?.ToLowerInvariant() switch
    {
        "en" => StopWordLanguage.English,
        "uk" => StopWordLanguage.Ukrainian,
        "ru" => StopWordLanguage.Russian,
        "de" => StopWordLanguage.German,
        "fr" => StopWordLanguage.French,
        "es" => StopWordLanguage.Spanish,
        _ => StopWordLanguage.None
    };

    public static IReadOnlyList<StopWordLanguage> All { get; } = new[]
    {
        StopWordLanguage.None,
        StopWordLanguage.English,
        StopWordLanguage.Ukrainian,
        StopWordLanguage.Russian,
        StopWordLanguage.German,
        StopWordLanguage.French,
        StopWordLanguage.Spanish
    };
}
