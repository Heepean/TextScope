using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Application.Services;

/// <summary>
/// Keeps the last <see cref="AnalysisRules.MaxHistoryEntries"/> analyses. The in-memory list
/// is always the newest first, matching the UI ordering.
/// </summary>
public sealed class HistoryService : IDisposable
{
    private readonly IHistoryRepository _repository;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<AnalysisHistoryEntry> _entries = new();
    private volatile bool _loaded;

    public HistoryService(IHistoryRepository repository, IAppLogger logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public IReadOnlyList<AnalysisHistoryEntry> Entries => _entries;

    public LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>>? LastLoadOutcome { get; private set; }

    public event EventHandler? Changed;

    public async Task<LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>>> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        var outcome = await _repository.LoadAsync(cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _entries.Clear();
            foreach (var entry in outcome.Value.OrderByDescending(e => e.AnalyzedAt)
                         .Take(AnalysisRules.MaxHistoryEntries))
            {
                _entries.Add(entry);
            }
        }
        finally
        {
            _gate.Release();
        }

        _loaded = true;
        LastLoadOutcome = outcome;
        RaiseChanged();
        return outcome with { Value = _entries.ToArray() };
    }

    public async Task AddAsync(AnalysisHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        /* Never persist a partial list: the entries on disk must be merged in first. */
        await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _entries.Insert(0, entry);
            TrimExcess();
            await PersistAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        RaiseChanged();
    }

    public async Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var removed = _entries.RemoveAll(entry => entry.Id == id) > 0;
            if (!removed)
            {
                return false;
            }

            await PersistAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        RaiseChanged();
        return true;
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _entries.Clear();
            await PersistAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        RaiseChanged();
    }

    /// <summary>
    /// Loads the history file once. Mutating operations call this first so a fresh
    /// <see cref="HistoryService"/> can never overwrite existing entries with a single record.
    /// </summary>
    private async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return;
        }

        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

    private void TrimExcess()
    {
        if (_entries.Count > AnalysisRules.MaxHistoryEntries)
        {
            _entries.RemoveRange(AnalysisRules.MaxHistoryEntries,
                _entries.Count - AnalysisRules.MaxHistoryEntries);
        }
    }

    private async Task PersistAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _repository.SaveAsync(_entries.ToArray(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError("Could not save the history file.", exception);
            throw new TextScopeException(AppErrorCode.HistorySaveFailed,
                "Could not save the history file.", exception);
        }
    }

    public void Dispose() => _gate.Dispose();

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
