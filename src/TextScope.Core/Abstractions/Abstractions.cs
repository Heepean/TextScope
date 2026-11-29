using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Core.Abstractions;

/// <summary>Native analysis engine. Every implementation must be safe for concurrent calls.</summary>
public interface ITextAnalyzer
{
    NativeEngineInfo EngineInfo { get; }

    Task<TextAnalysisResult> AnalyzeAsync(string text, AnalysisOptions options,
        CancellationToken cancellationToken = default);
}

/// <summary>Local stop word language packs (JSON resources, no network).</summary>
public interface IStopWordProvider
{
    IReadOnlyList<StopWordLanguage> AvailableLanguages { get; }

    Task<IReadOnlyList<string>> GetStopWordsAsync(StopWordLanguage language,
        CancellationToken cancellationToken = default);
}

public interface IHistoryRepository
{
    Task<LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>>> LoadAsync(
        CancellationToken cancellationToken = default);

    Task SaveAsync(IReadOnlyList<AnalysisHistoryEntry> entries, CancellationToken cancellationToken = default);
}

public interface ISettingsRepository
{
    Task<LoadOutcome<AppSettings>> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}

/// <summary>Reads and writes TXT files with explicit encodings and atomic replacement.</summary>
public interface ITextFileService
{
    Task<DocumentLoadResult> LoadAsync(string path, TextEncodingChoice? forcedEncoding = null,
        CancellationToken cancellationToken = default);

    /// <summary>Writes the text atomically (temporary file next to the target, then replace).</summary>
    Task SaveAsync(string path, string text, TextEncodingKind encoding,
        CancellationToken cancellationToken = default);

    /// <summary>Quick read of the first bytes, used to probe an unknown encoding.</summary>
    Task<IReadOnlyList<EncodingFallback>> ProbeFallbacksAsync(string path,
        CancellationToken cancellationToken = default);
}

public interface IReportExporter
{
    ExportFormat Format { get; }

    string FileExtension { get; }

    Task ExportAsync(ReportExportContext context, string targetPath,
        CancellationToken cancellationToken = default);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>
/// Diagnostic log. Implementations must never write document content: only messages and
/// exception metadata (sanitised paths are the caller's responsibility).
/// </summary>
public interface IAppLogger
{
    string LogFilePath { get; }

    void LogInformation(string message);

    void LogWarning(string message, Exception? exception = null);

    void LogError(string message, Exception? exception = null);
}
