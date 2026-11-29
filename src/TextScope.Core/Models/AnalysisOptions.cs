using TextScope.Core.Enums;

namespace TextScope.Core.Models;

/// <summary>
/// Parameters of a single analysis run. Every value is validated twice: here (managed
/// side) and inside the native engine, so a corrupted settings file can never make the
/// engine produce a wrong result.
/// </summary>
public sealed record AnalysisOptions
{
    public int TopCount { get; init; } = AnalysisRules.DefaultTopCount;

    public int MinimumFrequency { get; init; } = AnalysisRules.DefaultMinimumFrequency;

    public bool ExcludeStopWords { get; init; }

    public StopWordLanguage StopWordLanguage { get; init; } = StopWordLanguage.None;

    public int ReadingSpeedWordsPerMinute { get; init; } = AnalysisRules.DefaultReadingSpeed;

    public string Locale { get; init; } = AnalysisRules.DefaultLocale;

    /// <summary>
    /// Resolved stop words for the current run. Filled by the application layer from the
    /// local language packs; never persisted inside the analysis options.
    /// </summary>
    public IReadOnlyList<string> StopWords { get; init; } = Array.Empty<string>();

    public static AnalysisOptions Default { get; } = new();

    public bool TryValidate(out IReadOnlyList<string> errors)
    {
        var list = new List<string>();
        if (TopCount < AnalysisRules.MinTopCount || TopCount > AnalysisRules.MaxTopCount)
        {
            list.Add($"TopCount must be between {AnalysisRules.MinTopCount} and {AnalysisRules.MaxTopCount}.");
        }

        if (MinimumFrequency < AnalysisRules.MinMinimumFrequency ||
            MinimumFrequency > AnalysisRules.MaxMinimumFrequency)
        {
            list.Add(
                $"MinimumFrequency must be between {AnalysisRules.MinMinimumFrequency} and {AnalysisRules.MaxMinimumFrequency}.");
        }

        if (ReadingSpeedWordsPerMinute < AnalysisRules.MinReadingSpeed ||
            ReadingSpeedWordsPerMinute > AnalysisRules.MaxReadingSpeed)
        {
            list.Add(
                $"ReadingSpeedWordsPerMinute must be between {AnalysisRules.MinReadingSpeed} and {AnalysisRules.MaxReadingSpeed}.");
        }

        if (string.IsNullOrWhiteSpace(Locale) || Locale.Length > 64)
        {
            list.Add("Locale must be a non-empty BCP-47 tag shorter than 64 characters.");
        }

        if (StopWords.Count > AnalysisRules.MaxStopWordsPerRequest)
        {
            list.Add($"At most {AnalysisRules.MaxStopWordsPerRequest} stop words can be sent.");
        }

        errors = list;
        return list.Count == 0;
    }

    /// <summary>Returns a copy with every value clamped into the supported range.</summary>
    public AnalysisOptions Clamp()
    {
        return this with
        {
            TopCount = Math.Clamp(TopCount, AnalysisRules.MinTopCount, AnalysisRules.MaxTopCount),
            MinimumFrequency = Math.Clamp(MinimumFrequency, AnalysisRules.MinMinimumFrequency,
                AnalysisRules.MaxMinimumFrequency),
            ReadingSpeedWordsPerMinute = Math.Clamp(ReadingSpeedWordsPerMinute,
                AnalysisRules.MinReadingSpeed, AnalysisRules.MaxReadingSpeed),
            Locale = string.IsNullOrWhiteSpace(Locale) ? AnalysisRules.DefaultLocale : Locale.Trim()
        };
    }

    /// <summary>Options that are persisted in settings and history (no resolved stop words).</summary>
    public AnalysisOptions ToPersistable() => this with { StopWords = Array.Empty<string>() };
}
