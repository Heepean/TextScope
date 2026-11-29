using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Application.Services;

/// <summary>Loads, validates and persists <see cref="AppSettings"/>.</summary>
public sealed class SettingsService : IDisposable
{
    private readonly ISettingsRepository _repository;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SettingsService(ISettingsRepository repository, IAppLogger logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public AppSettings Current { get; private set; } = AppSettings.Default;

    public bool IsLoaded { get; private set; }

    public LoadOutcome<AppSettings>? LastLoadOutcome { get; private set; }

    public event EventHandler<AppSettings>? Changed;

    public async Task<LoadOutcome<AppSettings>> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (IsLoaded && LastLoadOutcome is not null)
        {
            /* Loading is idempotent: callers may ask for the settings more than once. */
            return LastLoadOutcome with { Value = Current };
        }

        var outcome = await _repository.LoadAsync(cancellationToken).ConfigureAwait(false);
        Current = outcome.Value.Sanitize();
        IsLoaded = true;
        LastLoadOutcome = outcome;

        if (outcome.RecoveredFromCorruption)
        {
            _logger.LogWarning($"Settings were corrupted and defaults were restored. Backup: {outcome.BackupPath}");
        }

        Changed?.Invoke(this, Current);
        return outcome with { Value = Current };
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var sanitized = settings.Sanitize();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _repository.SaveAsync(sanitized, cancellationToken).ConfigureAwait(false);
            Current = sanitized;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError("Could not save the settings file.", exception);
            throw new TextScopeException(AppErrorCode.SettingsSaveFailed,
                "Could not save the settings file.", exception);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, Current);
    }

    public void Dispose() => _gate.Dispose();

    public Task UpdateAsync(Func<AppSettings, AppSettings> mutate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        return SaveAsync(mutate(Current), cancellationToken);
    }
}
