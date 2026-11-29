using TextScope.Core.Enums;

namespace TextScope.Core.Models;

/// <summary>User settings persisted to %LocalAppData%\TextScope\settings.json.</summary>
public sealed record AppSettings
{
    public int SchemaVersion { get; init; } = AnalysisRules.SettingsSchemaVersion;

    public AppTheme Theme { get; init; } = AppTheme.Light;

    public int FontSize { get; init; } = AnalysisRules.DefaultFontSize;

    public int TopCount { get; init; } = AnalysisRules.DefaultTopCount;

    public int ReadingSpeedWordsPerMinute { get; init; } = AnalysisRules.DefaultReadingSpeed;

    public int MinimumFrequency { get; init; } = AnalysisRules.DefaultMinimumFrequency;

    public bool ExcludeStopWords { get; init; }

    public StopWordLanguage StopWordLanguage { get; init; } = StopWordLanguage.None;

    public CsvDelimiter CsvDelimiter { get; init; } = CsvDelimiter.Comma;

    public string Locale { get; init; } = AnalysisRules.DefaultLocale;

    /// <summary>When true the history stores the document path; false by default (privacy).</summary>
    public bool StoreDocumentPathInHistory { get; init; }

    /* Window placement. 0 means "not set yet - use a size relative to the working area". */
    public double WindowWidth { get; init; }

    public double WindowHeight { get; init; }

    public double WindowLeft { get; init; }

    public double WindowTop { get; init; }

    public bool WindowMaximized { get; init; }

    /// <summary>Interface language; <see cref="UiLanguage.System"/> follows Windows.</summary>
    public UiLanguage UiLanguage { get; init; } = UiLanguage.System;

    public static AppSettings Default { get; } = new();

    public AnalysisOptions ToAnalysisOptions(IReadOnlyList<string>? stopWords = null) => new()
    {
        TopCount = TopCount,
        MinimumFrequency = MinimumFrequency,
        ExcludeStopWords = ExcludeStopWords,
        StopWordLanguage = StopWordLanguage,
        ReadingSpeedWordsPerMinute = ReadingSpeedWordsPerMinute,
        Locale = Locale,
        StopWords = stopWords ?? Array.Empty<string>()
    };

    public AppSettings ApplyAnalysisOptions(AnalysisOptions options) => this with
    {
        TopCount = options.TopCount,
        MinimumFrequency = options.MinimumFrequency,
        ExcludeStopWords = options.ExcludeStopWords,
        StopWordLanguage = options.StopWordLanguage,
        ReadingSpeedWordsPerMinute = options.ReadingSpeedWordsPerMinute,
        Locale = options.Locale
    };

    /// <summary>Clamps every value so a hand-edited JSON file cannot break the UI.</summary>
    public AppSettings Sanitize()
    {
        return this with
        {
            FontSize = Math.Clamp(FontSize, AnalysisRules.MinFontSize, AnalysisRules.MaxFontSize),
            TopCount = Math.Clamp(TopCount, AnalysisRules.MinTopCount, AnalysisRules.MaxTopCount),
            MinimumFrequency = Math.Clamp(MinimumFrequency, AnalysisRules.MinMinimumFrequency,
                AnalysisRules.MaxMinimumFrequency),
            ReadingSpeedWordsPerMinute = Math.Clamp(ReadingSpeedWordsPerMinute,
                AnalysisRules.MinReadingSpeed, AnalysisRules.MaxReadingSpeed),
            Locale = string.IsNullOrWhiteSpace(Locale) || Locale.Length > 64
                ? AnalysisRules.DefaultLocale
                : Locale,
            WindowWidth = ClampDimension(WindowWidth, 900, 8000),
            WindowHeight = ClampDimension(WindowHeight, 560, 8000),
            WindowLeft = ClampCoordinate(WindowLeft),
            WindowTop = ClampCoordinate(WindowTop),
            Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.Light,
            CsvDelimiter = Enum.IsDefined(CsvDelimiter) ? CsvDelimiter : CsvDelimiter.Comma,
            UiLanguage = Enum.IsDefined(UiLanguage) ? UiLanguage : UiLanguage.System,
            StopWordLanguage = Enum.IsDefined(StopWordLanguage) ? StopWordLanguage : StopWordLanguage.None,
            SchemaVersion = AnalysisRules.SettingsSchemaVersion
        };
    }

    private static double ClampDimension(double value, double minimum, double maximum) =>
        value <= 0 ? 0 : Math.Clamp(value, minimum, maximum);

    private static double ClampCoordinate(double value) =>
        double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Clamp(value, -20000, 20000);
}
