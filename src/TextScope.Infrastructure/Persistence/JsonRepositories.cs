using System.Text;
using System.Text.Json;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure.Files;

namespace TextScope.Infrastructure.Persistence;

/// <summary>
/// settings.json store. Missing file -> defaults. Unreadable file or unsupported schema
/// version -> the file is copied to the backups folder, defaults are used and the outcome
/// reports the recovery so the UI can tell the user.
/// </summary>
public sealed class JsonSettingsRepository : ISettingsRepository
{
    private readonly AppDataPaths _paths;
    private readonly IAppLogger _logger;
    private readonly JsonSerializerOptions _jsonOptions = JsonStoreOptions.Create();

    public JsonSettingsRepository(AppDataPaths paths, IAppLogger logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public async Task<LoadOutcome<AppSettings>> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(_paths.SettingsFile))
            {
                return new LoadOutcome<AppSettings>
                {
                    Value = AppSettings.Default,
                    CreatedDefaults = true
                };
            }

            var json = await File.ReadAllTextAsync(_paths.SettingsFile, Encoding.UTF8, cancellationToken)
                .ConfigureAwait(false);
            var dto = JsonSerializer.Deserialize<SettingsFileDto>(json, _jsonOptions);
            if (dto is null)
            {
                return Recover("settings.json deserialised to null");
            }

            if (dto.SchemaVersion > AnalysisRules.SettingsSchemaVersion || dto.SchemaVersion < 0)
            {
                return Recover($"unsupported settings schema version {dto.SchemaVersion}");
            }

            return new LoadOutcome<AppSettings> { Value = dto.ToModel().Sanitize() };
        }
        catch (JsonException exception)
        {
            return Recover($"invalid settings JSON: {exception.Message}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Recover($"could not read settings: {exception.GetType().Name}");
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _paths.EnsureCreated();
        var dto = SettingsFileDto.FromModel(settings.Sanitize());
        var json = JsonSerializer.Serialize(dto, _jsonOptions);
        await AtomicFile.WriteAllTextAsync(_paths.SettingsFile, json, new UTF8Encoding(false), cancellationToken)
            .ConfigureAwait(false);
    }

    private LoadOutcome<AppSettings> Recover(string reason)
    {
        var backupPath = CorruptedFileBackup.TryBackup(_paths.SettingsFile, _paths.BackupsDirectory, "settings");
        _logger.LogWarning($"Settings file could not be used ({reason}); defaults restored. Backup: {backupPath ?? "none"}");
        return new LoadOutcome<AppSettings>
        {
            Value = AppSettings.Default,
            RecoveredFromCorruption = true,
            BackupPath = backupPath
        };
    }
}

/// <summary>
/// history.json store: newest first, limited to <see cref="AnalysisRules.MaxHistoryEntries"/>.
/// Corruption is handled exactly like the settings store.
/// </summary>
public sealed class JsonHistoryRepository : IHistoryRepository
{
    private readonly AppDataPaths _paths;
    private readonly IAppLogger _logger;
    private readonly JsonSerializerOptions _jsonOptions = JsonStoreOptions.Create();

    public JsonHistoryRepository(AppDataPaths paths, IAppLogger logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public async Task<LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>>> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(_paths.HistoryFile))
            {
                return new LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>>
                {
                    Value = Array.Empty<AnalysisHistoryEntry>(),
                    CreatedDefaults = true
                };
            }

            var json = await File.ReadAllTextAsync(_paths.HistoryFile, Encoding.UTF8, cancellationToken)
                .ConfigureAwait(false);
            var dto = JsonSerializer.Deserialize<HistoryFileDto>(json, _jsonOptions);
            if (dto is null)
            {
                return Recover("history.json deserialised to null");
            }

            if (dto.SchemaVersion > AnalysisRules.HistorySchemaVersion || dto.SchemaVersion < 0)
            {
                return Recover($"unsupported history schema version {dto.SchemaVersion}");
            }

            var entries = dto.Entries
                .Where(entry => entry is not null)
                .Select(entry => entry.ToModel())
                .OrderByDescending(entry => entry.AnalyzedAt)
                .Take(AnalysisRules.MaxHistoryEntries)
                .ToArray();

            return new LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>> { Value = entries };
        }
        catch (JsonException exception)
        {
            return Recover($"invalid history JSON: {exception.Message}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Recover($"could not read history: {exception.GetType().Name}");
        }
    }

    public async Task SaveAsync(IReadOnlyList<AnalysisHistoryEntry> entries,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _paths.EnsureCreated();

        var dto = new HistoryFileDto
        {
            SchemaVersion = AnalysisRules.HistorySchemaVersion,
            Entries = entries
                .OrderByDescending(entry => entry.AnalyzedAt)
                .Take(AnalysisRules.MaxHistoryEntries)
                .Select(HistoryEntryDto.FromModel)
                .ToList()
        };

        var json = JsonSerializer.Serialize(dto, _jsonOptions);
        await AtomicFile.WriteAllTextAsync(_paths.HistoryFile, json, new UTF8Encoding(false), cancellationToken)
            .ConfigureAwait(false);
    }

    private LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>> Recover(string reason)
    {
        var backupPath = CorruptedFileBackup.TryBackup(_paths.HistoryFile, _paths.BackupsDirectory, "history");
        _logger.LogWarning($"History file could not be used ({reason}); history cleared. Backup: {backupPath ?? "none"}");
        return new LoadOutcome<IReadOnlyList<AnalysisHistoryEntry>>
        {
            Value = Array.Empty<AnalysisHistoryEntry>(),
            RecoveredFromCorruption = true,
            BackupPath = backupPath
        };
    }
}
