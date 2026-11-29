using System.Text.Json.Serialization;

namespace TextScope.Infrastructure.Native;

/* JSON contract with the native engine. Property names must match NATIVE_API_SPEC.md. */

internal sealed class NativeOptionsDto
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("topCount")]
    public int TopCount { get; set; }

    [JsonPropertyName("minimumFrequency")]
    public int MinimumFrequency { get; set; } = 1;

    [JsonPropertyName("excludeStopWords")]
    public bool ExcludeStopWords { get; set; }

    [JsonPropertyName("stopWordLanguage")]
    public string StopWordLanguage { get; set; } = "none";

    [JsonPropertyName("stopWords")]
    public IReadOnlyList<string> StopWords { get; set; } = Array.Empty<string>();

    [JsonPropertyName("readingSpeedWordsPerMinute")]
    public int ReadingSpeedWordsPerMinute { get; set; } = 200;

    [JsonPropertyName("locale")]
    public string Locale { get; set; } = "und";
}

internal sealed class NativeAnalysisResponse
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("statistics")]
    public NativeStatisticsDto? Statistics { get; set; }

    [JsonPropertyName("frequencyDenominator")]
    public long FrequencyDenominator { get; set; }

    [JsonPropertyName("topWords")]
    public List<NativeWordDto>? TopWords { get; set; }

    [JsonPropertyName("engine")]
    public NativeEngineDto? Engine { get; set; }

    [JsonPropertyName("error")]
    public NativeErrorDto? Error { get; set; }
}

internal sealed class NativeStatisticsDto
{
    [JsonPropertyName("characters")]
    public long Characters { get; set; }

    [JsonPropertyName("charactersWithoutWhitespace")]
    public long CharactersWithoutWhitespace { get; set; }

    [JsonPropertyName("words")]
    public long Words { get; set; }

    [JsonPropertyName("lines")]
    public long Lines { get; set; }

    [JsonPropertyName("paragraphs")]
    public long Paragraphs { get; set; }

    [JsonPropertyName("sentencesEstimate")]
    public long SentencesEstimate { get; set; }

    [JsonPropertyName("averageWordLength")]
    public double AverageWordLength { get; set; }

    [JsonPropertyName("readingTimeMinutes")]
    public long ReadingTimeMinutes { get; set; }
}

internal sealed class NativeWordDto
{
    [JsonPropertyName("word")]
    public string? Word { get; set; }

    [JsonPropertyName("normalizedWord")]
    public string? NormalizedWord { get; set; }

    [JsonPropertyName("count")]
    public long Count { get; set; }

    [JsonPropertyName("percentage")]
    public double Percentage { get; set; }

    [JsonPropertyName("rank")]
    public int Rank { get; set; }
}

internal sealed class NativeEngineDto
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("apiVersion")]
    public int ApiVersion { get; set; }

    [JsonPropertyName("unicodeLibrary")]
    public string? UnicodeLibrary { get; set; }

    [JsonPropertyName("unicodeVersion")]
    public string? UnicodeVersion { get; set; }
}

internal sealed class NativeErrorDto
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}
