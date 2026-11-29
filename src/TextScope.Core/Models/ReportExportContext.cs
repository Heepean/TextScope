using TextScope.Core.Enums;

namespace TextScope.Core.Models;

/// <summary>Everything a report exporter needs. Contains no document text.</summary>
public sealed record ReportExportContext
{
    public required TextAnalysisResult Result { get; init; }

    public string ApplicationName { get; init; } = AnalysisRules.ApplicationName;

    public string ApplicationVersion { get; init; } = AnalysisRules.ApplicationVersion;

    public CsvDelimiter CsvDelimiter { get; init; } = CsvDelimiter.Comma;

    public string? DocumentName => Result.DocumentName;

    public string? DocumentPath => Result.DocumentPath;
}
