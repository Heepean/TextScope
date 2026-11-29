using System.Diagnostics;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Application.Services;

/// <summary>
/// Validates the request, resolves stop words, runs the analysis in the native engine and
/// records the result in the history. A history write failure is logged but never fails the
/// analysis itself.
/// </summary>
public sealed class TextAnalysisService : IDisposable
{
    private readonly ITextAnalyzer _analyzer;
    private readonly IStopWordProvider _stopWordProvider;
    private readonly HistoryService _historyService;
    private readonly SettingsService _settingsService;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public TextAnalysisService(ITextAnalyzer analyzer, IStopWordProvider stopWordProvider,
        HistoryService historyService, SettingsService settingsService, IAppLogger logger)
    {
        _analyzer = analyzer;
        _stopWordProvider = stopWordProvider;
        _historyService = historyService;
        _settingsService = settingsService;
        _logger = logger;
    }

    public NativeEngineInfo EngineInfo => _analyzer.EngineInfo;

    public async Task<TextAnalysisResult> AnalyzeAsync(string text, AnalysisOptions options,
        TextDocument? document = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);

        var byteCount = System.Text.Encoding.UTF8.GetByteCount(text);
        if (byteCount > AnalysisRules.MaxInputBytes)
        {
            ThrowTooLarge();
        }

        var normalized = options.Clamp();
        if (!normalized.TryValidate(out var errors))
        {
            throw new TextScopeException(AppErrorCode.NativeInvalidOptions,
                "Analysis options are invalid: " + string.Join(" ", errors), null, string.Join(" ", errors));
        }

        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            throw new TextScopeException(AppErrorCode.AnalysisInProgress,
                "Another analysis is already running.");
        }

        try
        {
            IReadOnlyList<string> stopWords = Array.Empty<string>();
            if (normalized.ExcludeStopWords && normalized.StopWordLanguage != StopWordLanguage.None)
            {
                stopWords = await _stopWordProvider
                    .GetStopWordsAsync(normalized.StopWordLanguage, cancellationToken)
                    .ConfigureAwait(false);
            }

            var effectiveOptions = normalized with { StopWords = stopWords };

            var stopwatch = Stopwatch.StartNew();
            var core = await _analyzer
                .AnalyzeAsync(text, effectiveOptions, cancellationToken)
                .ConfigureAwait(false);
            stopwatch.Stop();

            var result = core with
            {
                Options = normalized.ToPersistable(),
                Duration = core.Duration > TimeSpan.Zero ? core.Duration : stopwatch.Elapsed,
                DocumentName = document?.DisplayName,
                DocumentPath = document?.FilePath
            };

            await TryRecordHistoryAsync(result, document, cancellationToken).ConfigureAwait(false);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task TryRecordHistoryAsync(TextAnalysisResult result, TextDocument? document,
        CancellationToken cancellationToken)
    {
        try
        {
            var settings = _settingsService.Current;
            var path = settings.StoreDocumentPathInHistory ? document?.FilePath : null;
            var entry = AnalysisHistoryEntry.FromResult(result, path, AnalysisRules.MaxHistoryTopWords);
            await _historyService.AddAsync(entry, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError("Could not write the analysis to the history file.", exception);
        }
    }

    public void Dispose() => _gate.Dispose();

    private static void ThrowTooLarge()
    {
        throw new TextScopeException(AppErrorCode.DocumentTooLarge,
            "Document exceeds the UTF-8 analysis limit.",
            null,
            AnalysisRules.MaxInputBytes / (1024 * 1024));
    }
}
