using TextScope.Core;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Infrastructure.Persistence;

/// <summary>On-disk schema for settings.json (schemaVersion 1).</summary>
internal sealed class SettingsFileDto
{
    public int SchemaVersion { get; set; } = AnalysisRules.SettingsSchemaVersion;

    public string? Theme { get; set; }

    public int FontSize { get; set; } = AnalysisRules.DefaultFontSize;

    public int TopCount { get; set; } = AnalysisRules.DefaultTopCount;

    public int ReadingSpeedWordsPerMinute { get; set; } = AnalysisRules.DefaultReadingSpeed;

    public int MinimumFrequency { get; set; } = AnalysisRules.DefaultMinimumFrequency;

    public bool ExcludeStopWords { get; set; }

    public string? StopWordLanguage { get; set; }

    public string? CsvDelimiter { get; set; }

    public string? Locale { get; set; }

    public bool StoreDocumentPathInHistory { get; set; }

    public double WindowWidth { get; set; }

    public double WindowHeight { get; set; }

    public double WindowLeft { get; set; }

    public double WindowTop { get; set; }

    public bool WindowMaximized { get; set; }

    public string? UiLanguage { get; set; }

    public static SettingsFileDto FromModel(AppSettings settings) => new()
    {
        SchemaVersion = AnalysisRules.SettingsSchemaVersion,
        Theme = settings.Theme.ToString(),
        FontSize = settings.FontSize,
        TopCount = settings.TopCount,
        ReadingSpeedWordsPerMinute = settings.ReadingSpeedWordsPerMinute,
        MinimumFrequency = settings.MinimumFrequency,
        ExcludeStopWords = settings.ExcludeStopWords,
        StopWordLanguage = StopWordLanguages.ToCode(settings.StopWordLanguage),
        CsvDelimiter = settings.CsvDelimiter.ToString(),
        Locale = settings.Locale,
        StoreDocumentPathInHistory = settings.StoreDocumentPathInHistory,
        WindowWidth = settings.WindowWidth,
        WindowHeight = settings.WindowHeight,
        WindowLeft = settings.WindowLeft,
        WindowTop = settings.WindowTop,
        WindowMaximized = settings.WindowMaximized,
        UiLanguage = settings.UiLanguage.ToString()
    };

    public AppSettings ToModel() => new AppSettings
    {
        SchemaVersion = AnalysisRules.SettingsSchemaVersion,
        Theme = ParseEnum(Theme, AppTheme.Light),
        FontSize = FontSize,
        TopCount = TopCount,
        ReadingSpeedWordsPerMinute = ReadingSpeedWordsPerMinute,
        MinimumFrequency = MinimumFrequency,
        ExcludeStopWords = ExcludeStopWords,
        StopWordLanguage = StopWordLanguages.FromCode(StopWordLanguage),
        CsvDelimiter = ParseEnum(CsvDelimiter, TextScope.Core.Enums.CsvDelimiter.Comma),
        Locale = string.IsNullOrWhiteSpace(Locale) ? AnalysisRules.DefaultLocale : Locale,
        StoreDocumentPathInHistory = StoreDocumentPathInHistory,
        WindowWidth = WindowWidth,
        WindowHeight = WindowHeight,
        WindowLeft = WindowLeft,
        WindowTop = WindowTop,
        WindowMaximized = WindowMaximized,
        UiLanguage = ParseEnum(UiLanguage, TextScope.Core.Enums.UiLanguage.System)
    };

    private static TEnum ParseEnum<TEnum>(string? value, TEnum fallback) where TEnum : struct, Enum
    {
        return Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) ? parsed : fallback;
    }
}

internal sealed class HistoryFileDto
{
    public int SchemaVersion { get; set; } = AnalysisRules.HistorySchemaVersion;

    public List<HistoryEntryDto> Entries { get; set; } = new();
}

internal sealed class HistoryEntryDto
{
    public Guid Id { get; set; }

    public DateTimeOffset AnalyzedAt { get; set; }

    public string DocumentName { get; set; } = string.Empty;

    public string? DocumentPath { get; set; }

    public StatisticsDto Statistics { get; set; } = new();

    public long FrequencyDenominator { get; set; }

    public OptionsDto Options { get; set; } = new();

    public List<WordDto> TopWords { get; set; } = new();

    public long DurationMilliseconds { get; set; }

    public string? EngineName { get; set; }

    public string? EngineVersion { get; set; }

    public string? UnicodeLibrary { get; set; }

    public static HistoryEntryDto FromModel(AnalysisHistoryEntry entry) => new()
    {
        Id = entry.Id,
        AnalyzedAt = entry.AnalyzedAt,
        DocumentName = entry.DocumentName,
        DocumentPath = entry.DocumentPath,
        Statistics = StatisticsDto.FromModel(entry.Statistics),
        FrequencyDenominator = entry.FrequencyDenominator,
        Options = OptionsDto.FromModel(entry.Options),
        TopWords = entry.TopWords.Select(WordDto.FromModel).ToList(),
        DurationMilliseconds = entry.DurationMilliseconds,
        EngineName = entry.Engine.Name,
        EngineVersion = entry.Engine.Version,
        UnicodeLibrary = entry.Engine.UnicodeLibrary
    };

    public AnalysisHistoryEntry ToModel() => new()
    {
        Id = Id == Guid.Empty ? Guid.NewGuid() : Id,
        AnalyzedAt = AnalyzedAt,
        DocumentName = DocumentName ?? string.Empty,
        DocumentPath = string.IsNullOrWhiteSpace(DocumentPath) ? null : DocumentPath,
        Statistics = Statistics.ToModel(),
        FrequencyDenominator = FrequencyDenominator,
        Options = Options.ToModel(),
        TopWords = (TopWords ?? new List<WordDto>())
            .Take(AnalysisRules.MaxHistoryTopWords)
            .Select(word => word.ToModel())
            .ToArray(),
        DurationMilliseconds = DurationMilliseconds,
        Engine = new NativeEngineInfo
        {
            Name = string.IsNullOrWhiteSpace(EngineName) ? "TextScope.Native" : EngineName,
            Version = string.IsNullOrWhiteSpace(EngineVersion) ? "unknown" : EngineVersion,
            ApiVersion = AnalysisRules.NativeApiVersion,
            UnicodeLibrary = string.IsNullOrWhiteSpace(UnicodeLibrary) ? "ICU" : UnicodeLibrary
        }
    };
}

internal sealed class StatisticsDto
{
    public long Characters { get; set; }

    public long CharactersWithoutWhitespace { get; set; }

    public long Words { get; set; }

    public long Lines { get; set; }

    public long Paragraphs { get; set; }

    public long SentencesEstimate { get; set; }

    public double AverageWordLength { get; set; }

    public long ReadingTimeMinutes { get; set; }

    public static StatisticsDto FromModel(TextStatistics statistics) => new()
    {
        Characters = statistics.Characters,
        CharactersWithoutWhitespace = statistics.CharactersWithoutWhitespace,
        Words = statistics.Words,
        Lines = statistics.Lines,
        Paragraphs = statistics.Paragraphs,
        SentencesEstimate = statistics.SentencesEstimate,
        AverageWordLength = statistics.AverageWordLength,
        ReadingTimeMinutes = statistics.ReadingTimeMinutes
    };

    public TextStatistics ToModel() => new()
    {
        Characters = Characters,
        CharactersWithoutWhitespace = CharactersWithoutWhitespace,
        Words = Words,
        Lines = Lines,
        Paragraphs = Paragraphs,
        SentencesEstimate = SentencesEstimate,
        AverageWordLength = AverageWordLength,
        ReadingTimeMinutes = ReadingTimeMinutes
    };
}

internal sealed class OptionsDto
{
    public int TopCount { get; set; } = AnalysisRules.DefaultTopCount;

    public int MinimumFrequency { get; set; } = AnalysisRules.DefaultMinimumFrequency;

    public bool ExcludeStopWords { get; set; }

    public string? StopWordLanguage { get; set; }

    public int ReadingSpeedWordsPerMinute { get; set; } = AnalysisRules.DefaultReadingSpeed;

    public string? Locale { get; set; }

    public static OptionsDto FromModel(AnalysisOptions options) => new()
    {
        TopCount = options.TopCount,
        MinimumFrequency = options.MinimumFrequency,
        ExcludeStopWords = options.ExcludeStopWords,
        StopWordLanguage = StopWordLanguages.ToCode(options.StopWordLanguage),
        ReadingSpeedWordsPerMinute = options.ReadingSpeedWordsPerMinute,
        Locale = options.Locale
    };

    public AnalysisOptions ToModel() => new()
    {
        TopCount = TopCount,
        MinimumFrequency = MinimumFrequency,
        ExcludeStopWords = ExcludeStopWords,
        StopWordLanguage = StopWordLanguages.FromCode(StopWordLanguage),
        ReadingSpeedWordsPerMinute = ReadingSpeedWordsPerMinute,
        Locale = string.IsNullOrWhiteSpace(Locale) ? AnalysisRules.DefaultLocale : Locale
    };
}

internal sealed class WordDto
{
    public string Word { get; set; } = string.Empty;

    public string NormalizedWord { get; set; } = string.Empty;

    public long Count { get; set; }

    public double Percentage { get; set; }

    public int Rank { get; set; }

    public static WordDto FromModel(WordFrequency word) => new()
    {
        Word = word.Word,
        NormalizedWord = word.NormalizedWord,
        Count = word.Count,
        Percentage = word.Percentage,
        Rank = word.Rank
    };

    public WordFrequency ToModel() => new()
    {
        Word = Word ?? string.Empty,
        NormalizedWord = string.IsNullOrEmpty(NormalizedWord) ? Word ?? string.Empty : NormalizedWord,
        Count = Count,
        Percentage = Percentage,
        Rank = Rank
    };
}
