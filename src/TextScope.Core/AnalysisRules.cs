namespace TextScope.Core;

/// <summary>
/// Single source of truth for every limit and default used by the engine, the UI, the
/// persistence layer and the tests. Values must stay in sync with the native engine.
/// </summary>
public static class AnalysisRules
{
    public const int MinTopCount = 5;
    public const int MaxTopCount = 100;
    public const int DefaultTopCount = 20;

    public const int MinMinimumFrequency = 1;
    public const int MaxMinimumFrequency = 1_000_000;
    public const int DefaultMinimumFrequency = 1;

    public const int MinReadingSpeed = 50;
    public const int MaxReadingSpeed = 1000;
    public const int DefaultReadingSpeed = 200;

    /// <summary>Base UTF-8 limit for a single analysis request: 50 MiB.</summary>
    public const long MaxInputBytes = 50L * 1024 * 1024;

    /// <summary>Hard safety limit for a native response buffer (64 MiB).</summary>
    public const long MaxNativeResponseBytes = 64L * 1024 * 1024;

    public const int MaxHistoryEntries = 100;
    public const int MaxHistoryTopWords = 20;

    public const int SettingsSchemaVersion = 1;
    public const int HistorySchemaVersion = 1;
    public const int NativeSchemaVersion = 1;
    public const int NativeApiVersion = 1;

    public const int MinFontSize = 11;
    public const int MaxFontSize = 32;
    public const int DefaultFontSize = 14;

    public const int MinStopWordLength = 1;
    public const int MaxStopWordsPerRequest = 10_000;

    public const string DefaultLocale = "und";
    public const string ApplicationName = "TextScope";
    public const string ApplicationVersion = "1.0.0";
}
