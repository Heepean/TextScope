using System.Globalization;
using System.Text;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure.Files;
using TextScope.Infrastructure.Localization;

/* Every interpolated value below is a pre-formatted string or a string literal, so the
   culture-sensitive formatting rule (CA1305) does not apply and is explicitly suppressed. */
#pragma warning disable CA1305

namespace TextScope.Infrastructure.Export;

/// <summary>
/// TXT report: header, document name, timestamp, options, statistics and the Top N table.
/// Labels come from <see cref="ReportStrings"/> so the report follows the UI language.
/// Numbers use the invariant culture so a report is reproducible on any machine.
/// </summary>
public sealed class TxtReportExporter : IReportExporter
{
    public ExportFormat Format => ExportFormat.Txt;

    public string FileExtension => ".txt";

    public async Task ExportAsync(ReportExportContext context, string targetPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);

        var content = BuildReport(context);
        await AtomicFile.WriteAllTextAsync(targetPath, content, new UTF8Encoding(false), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Builds the report text; exposed for tests.</summary>
    public static string BuildReport(ReportExportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = context.Result;
        var builder = new StringBuilder(4096);
        var line = new string('-', 72);

        builder.AppendLine(ReportStrings.Format("ReportTitleFormat", context.ApplicationName,
            context.ApplicationVersion));
        builder.AppendLine(line);
        builder.AppendLine($"{ReportStrings.Get("ReportAnalyzedAt")}: {result.AnalyzedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}");
        builder.AppendLine($"{ReportStrings.Get("ReportDocument")}: {context.DocumentName ?? ReportStrings.Get("ReportNone")}");
        builder.AppendLine($"{ReportStrings.Get("ReportPath")}: {context.DocumentPath ?? ReportStrings.Get("ReportNone")}");
        builder.AppendLine($"{ReportStrings.Get("ReportEngine")}: {result.Engine.Name} {result.Engine.Version} (API {result.Engine.ApiVersion}), Unicode: {result.Engine.UnicodeLibrary} {result.Engine.UnicodeVersion}");
        builder.AppendLine($"{ReportStrings.Get("ReportDuration")}: {result.Duration.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture)} ms");
        builder.AppendLine();

        builder.AppendLine(ReportStrings.Get("ReportParameters"));
        builder.AppendLine(line);
        builder.AppendLine($"  {ReportStrings.Get("ReportTopN")}: {result.Options.TopCount.ToString(CultureInfo.InvariantCulture)}");
        builder.AppendLine($"  {ReportStrings.Get("ReportMinimumFrequency")}: {result.Options.MinimumFrequency.ToString(CultureInfo.InvariantCulture)}");
        builder.AppendLine($"  {ReportStrings.Get("ReportExcludeStopWords")}: {(result.Options.ExcludeStopWords ? ReportStrings.Get("ReportYes") : ReportStrings.Get("ReportNo"))}");
        builder.AppendLine($"  {ReportStrings.Get("ReportStopWordLanguage")}: {(result.Options.ExcludeStopWords ? StopWordLanguages.ToCode(result.Options.StopWordLanguage) : ReportStrings.Get("ReportNone"))}");
        builder.AppendLine($"  {ReportStrings.Get("ReportReadingSpeed")}: {result.Options.ReadingSpeedWordsPerMinute.ToString(CultureInfo.InvariantCulture)} {ReportStrings.Get("ReportWordsPerMinute")}");
        builder.AppendLine($"  {ReportStrings.Get("ReportLocale")}: {result.Options.Locale}");
        builder.AppendLine();

        var statistics = result.Statistics;
        builder.AppendLine(ReportStrings.Get("ReportStatistics"));
        builder.AppendLine(line);
        AppendStatistic(builder, ReportStrings.Get("ReportCharacters"), statistics.Characters);
        AppendStatistic(builder, ReportStrings.Get("ReportCharactersNoWhitespace"),
            statistics.CharactersWithoutWhitespace);
        AppendStatistic(builder, ReportStrings.Get("ReportWords"), statistics.Words);
        AppendStatistic(builder, ReportStrings.Get("ReportLines"), statistics.Lines);
        AppendStatistic(builder, ReportStrings.Get("ReportParagraphs"), statistics.Paragraphs);
        AppendStatistic(builder, ReportStrings.Get("ReportSentences"), statistics.SentencesEstimate);
        builder.AppendLine($"  {ReportStrings.Get("ReportAverageWordLength")}: {statistics.AverageWordLength.ToString("F4", CultureInfo.InvariantCulture)}");
        AppendStatistic(builder, ReportStrings.Get("ReportReadingTime"), statistics.ReadingTimeMinutes);
        AppendStatistic(builder, ReportStrings.Get("ReportTokens"), result.FrequencyDenominator);
        builder.AppendLine();

        builder.AppendLine(ReportStrings.Format("ReportFrequencyTitle",
            result.Options.TopCount.ToString(CultureInfo.InvariantCulture)));
        builder.AppendLine(line);
        if (result.TopWords.Count == 0)
        {
            builder.AppendLine("  " + ReportStrings.Get("ReportNoData"));
        }
        else
        {
            var width = Math.Clamp(result.TopWords.Max(word => word.Word.Length), 16, 40);
            builder.AppendLine(
                $"  {ReportStrings.Get("ReportHeaderRank"),4}  {ReportStrings.Get("ReportHeaderWord").PadRight(width)}  {ReportStrings.Get("ReportHeaderCount"),10}  {ReportStrings.Get("ReportHeaderPercent"),8}");
            foreach (var word in result.TopWords)
            {
                var display = word.Word.Length <= width ? word.Word : word.Word[..width];
                builder.AppendLine(
                    $"  {word.Rank.ToString(CultureInfo.InvariantCulture),4}  {display.PadRight(width)}  {word.Count.ToString(CultureInfo.InvariantCulture),10}  {word.Percentage.ToString("F4", CultureInfo.InvariantCulture),8}");
                if (display.Length != word.Word.Length)
                {
                    builder.AppendLine("        " + ReportStrings.Format("ReportFullWord", word.Word));
                }
            }
        }

        builder.AppendLine();
        builder.AppendLine(line);
        builder.AppendLine(ReportStrings.Get("ReportFooter"));
        return builder.ToString();
    }

    private static void AppendStatistic(StringBuilder builder, string label, long value)
    {
        builder.AppendLine($"  {label}: {value.ToString(CultureInfo.InvariantCulture)}");
    }
}
