using System.Globalization;
using System.Text;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure.Files;

namespace TextScope.Infrastructure.Export;

/// <summary>
/// CSV report (UTF-8 with BOM so Excel detects the encoding).
/// <para>Documented column schema: <c>RecordType,Name,Value,Percentage,Rank</c></para>
/// <list type="bullet">
/// <item><c>Metadata</c> rows describe the report itself (application, version, document, time).</item>
/// <item><c>Statistic</c> rows use stable English statistic keys in <c>Name</c>.</item>
/// <item><c>Word</c> rows carry the display word, the count and the percentage.</item>
/// </list>
/// Values are RFC 4180 escaped: a value containing the delimiter, a quote or a line break is
/// wrapped in double quotes and inner quotes are doubled.
/// </summary>
public sealed class CsvReportExporter : IReportExporter
{
    public const string Header = "RecordType,Name,Value,Percentage,Rank";

    public ExportFormat Format => ExportFormat.Csv;

    public string FileExtension => ".csv";

    public async Task ExportAsync(ReportExportContext context, string targetPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);

        var content = BuildCsv(context, context.CsvDelimiter);
        /* UTF8Encoding(true) writes the BOM that Excel needs. */
        await AtomicFile.WriteAllTextAsync(targetPath, content, new UTF8Encoding(true), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Builds the CSV text; exposed for tests.</summary>
    public static string BuildCsv(ReportExportContext context, CsvDelimiter delimiter)
    {
        ArgumentNullException.ThrowIfNull(context);
        var separator = delimiter == CsvDelimiter.Semicolon ? ";" : ",";
        var builder = new StringBuilder(4096);

        AppendRow(builder, separator, "RecordType", "Name", "Value", "Percentage", "Rank");

        AppendRow(builder, separator, "Metadata", "application", context.ApplicationName, string.Empty, string.Empty);
        AppendRow(builder, separator, "Metadata", "version", context.ApplicationVersion, string.Empty, string.Empty);
        AppendRow(builder, separator, "Metadata", "document", context.DocumentName ?? string.Empty, string.Empty,
            string.Empty);
        AppendRow(builder, separator, "Metadata", "path", context.DocumentPath ?? string.Empty, string.Empty,
            string.Empty);
        AppendRow(builder, separator, "Metadata", "analyzedAt",
            context.Result.AnalyzedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
            string.Empty, string.Empty);
        AppendRow(builder, separator, "Metadata", "engine",
            $"{context.Result.Engine.Name} {context.Result.Engine.Version}", string.Empty, string.Empty);
        AppendRow(builder, separator, "Metadata", "unicodeLibrary",
            $"{context.Result.Engine.UnicodeLibrary} {context.Result.Engine.UnicodeVersion}".Trim(), string.Empty,
            string.Empty);
        AppendRow(builder, separator, "Metadata", "topCount",
            context.Result.Options.TopCount.ToString(CultureInfo.InvariantCulture), string.Empty, string.Empty);
        AppendRow(builder, separator, "Metadata", "minimumFrequency",
            context.Result.Options.MinimumFrequency.ToString(CultureInfo.InvariantCulture), string.Empty,
            string.Empty);
        AppendRow(builder, separator, "Metadata", "excludeStopWords",
            context.Result.Options.ExcludeStopWords ? "true" : "false", string.Empty, string.Empty);
        AppendRow(builder, separator, "Metadata", "stopWordLanguage",
            StopWordLanguages.ToCode(context.Result.Options.StopWordLanguage), string.Empty, string.Empty);
        AppendRow(builder, separator, "Metadata", "readingSpeedWordsPerMinute",
            context.Result.Options.ReadingSpeedWordsPerMinute.ToString(CultureInfo.InvariantCulture), string.Empty,
            string.Empty);
        AppendRow(builder, separator, "Metadata", "locale", context.Result.Options.Locale, string.Empty,
            string.Empty);

        var statistics = context.Result.Statistics;
        AppendStatistic(builder, separator, "characters", statistics.Characters);
        AppendStatistic(builder, separator, "charactersWithoutWhitespace", statistics.CharactersWithoutWhitespace);
        AppendStatistic(builder, separator, "words", statistics.Words);
        AppendStatistic(builder, separator, "lines", statistics.Lines);
        AppendStatistic(builder, separator, "paragraphs", statistics.Paragraphs);
        AppendStatistic(builder, separator, "sentencesEstimate", statistics.SentencesEstimate);
        AppendStatistic(builder, separator, "averageWordLength",
            statistics.AverageWordLength.ToString("F4", CultureInfo.InvariantCulture));
        AppendStatistic(builder, separator, "readingTimeMinutes", statistics.ReadingTimeMinutes);
        AppendStatistic(builder, separator, "frequencyDenominator", context.Result.FrequencyDenominator);

        foreach (var word in context.Result.TopWords)
        {
            AppendRow(builder, separator, "Word", word.Word,
                word.Count.ToString(CultureInfo.InvariantCulture),
                word.Percentage.ToString("F4", CultureInfo.InvariantCulture),
                word.Rank.ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static void AppendStatistic(StringBuilder builder, string separator, string name, long value)
        => AppendRow(builder, separator, "Statistic", name, value.ToString(CultureInfo.InvariantCulture),
            string.Empty, string.Empty);

    private static void AppendStatistic(StringBuilder builder, string separator, string name, string value)
        => AppendRow(builder, separator, "Statistic", name, value, string.Empty, string.Empty);

    private static void AppendRow(StringBuilder builder, string separator, params string[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(separator);
            }

            builder.Append(Escape(values[i], separator));
        }

        builder.Append("\r\n");
    }

    /// <summary>RFC 4180 compatible escaping.</summary>
    public static string Escape(string? value, string separator)
    {
        value ??= string.Empty;
        var needsQuotes = value.Contains(separator, StringComparison.Ordinal)
                          || value.Contains('"')
                          || value.Contains('\r')
                          || value.Contains('\n');
        if (!needsQuotes)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
