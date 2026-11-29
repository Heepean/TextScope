using System.Text.Json;
using TextScope.Application.Services;
using TextScope.Core;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure.Persistence;
using Xunit;

namespace TextScope.UnitTests;

public sealed class PersistenceTests
{
    [Fact]
    public async Task Settings_MissingFile_ReturnsDefaults()
    {
        using var workspace = new TempWorkspace();
        var repository = new JsonSettingsRepository(workspace.Paths, new InMemoryLogger());

        var outcome = await repository.LoadAsync();

        Assert.True(outcome.CreatedDefaults);
        Assert.False(outcome.RecoveredFromCorruption);
        Assert.Equal(AppSettings.Default, outcome.Value);
    }

    [Fact]
    public async Task Settings_RoundTrip_PreservesEveryValue()
    {
        using var workspace = new TempWorkspace();
        var repository = new JsonSettingsRepository(workspace.Paths, new InMemoryLogger());
        var settings = new AppSettings
        {
            Theme = AppTheme.Dark,
            FontSize = 18,
            TopCount = 42,
            MinimumFrequency = 3,
            ReadingSpeedWordsPerMinute = 320,
            ExcludeStopWords = true,
            StopWordLanguage = StopWordLanguage.Ukrainian,
            CsvDelimiter = CsvDelimiter.Semicolon,
            Locale = "uk-UA",
            StoreDocumentPathInHistory = true
        };

        await repository.SaveAsync(settings);
        var loaded = await repository.LoadAsync();

        Assert.Equal(settings, loaded.Value);
        Assert.False(loaded.RecoveredFromCorruption);
    }

    [Fact]
    public async Task Settings_CorruptedJson_IsBackedUpAndDefaultsRestored()
    {
        using var workspace = new TempWorkspace();
        var logger = new InMemoryLogger();
        workspace.WriteAllText("settings.json", "{ this is not json ", new System.Text.UTF8Encoding(false));
        var repository = new JsonSettingsRepository(workspace.Paths, logger);

        var outcome = await repository.LoadAsync();

        Assert.True(outcome.RecoveredFromCorruption);
        Assert.NotNull(outcome.BackupPath);
        Assert.True(File.Exists(outcome.BackupPath));
        Assert.False(File.Exists(workspace.Paths.SettingsFile));
        Assert.Equal(AppSettings.Default, outcome.Value);
        Assert.Contains(logger.Messages, message => message.StartsWith("WARN", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Settings_UnknownSchemaVersion_IsTreatedAsCorruption()
    {
        using var workspace = new TempWorkspace();
        workspace.WriteAllText("settings.json", "{\"schemaVersion\":99,\"theme\":\"Dark\"}",
            new System.Text.UTF8Encoding(false));
        var repository = new JsonSettingsRepository(workspace.Paths, new InMemoryLogger());

        var outcome = await repository.LoadAsync();

        Assert.True(outcome.RecoveredFromCorruption);
        Assert.Equal(AppSettings.Default, outcome.Value);
    }

    [Fact]
    public async Task Settings_FileContainsSchemaVersionAndIsUtf8()
    {
        using var workspace = new TempWorkspace();
        var repository = new JsonSettingsRepository(workspace.Paths, new InMemoryLogger());
        await repository.SaveAsync(AppSettings.Default with { Theme = AppTheme.Dark });

        var json = await File.ReadAllTextAsync(workspace.Paths.SettingsFile, System.Text.Encoding.UTF8);
        using var document = JsonDocument.Parse(json);

        Assert.Equal(AnalysisRules.SettingsSchemaVersion,
            document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Dark", document.RootElement.GetProperty("theme").GetString());
        Assert.Contains("csvDelimiter", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_RoundTrip_PreservesEntries()
    {
        using var workspace = new TempWorkspace();
        var repository = new JsonHistoryRepository(workspace.Paths, new InMemoryLogger());
        var entry = AnalysisHistoryEntry.FromResult(SampleResults.Create(), "C:\\docs\\sample.txt", 20);

        await repository.SaveAsync(new[] { entry });
        var loaded = await repository.LoadAsync();

        var restored = Assert.Single(loaded.Value);
        Assert.Equal(entry.Id, restored.Id);
        Assert.Equal(entry.DocumentName, restored.DocumentName);
        Assert.Equal(entry.DocumentPath, restored.DocumentPath);
        Assert.Equal(entry.Statistics.Words, restored.Statistics.Words);
        Assert.Equal(entry.TopWords.Count, restored.TopWords.Count);
        Assert.Equal(entry.Options.TopCount, restored.Options.TopCount);
    }

    [Fact]
    public async Task History_IsLimitedToOneHundredEntries()
    {
        using var workspace = new TempWorkspace();
        var logger = new InMemoryLogger();
        var repository = new JsonHistoryRepository(workspace.Paths, logger);
        var service = new HistoryService(repository, logger);

        for (var i = 0; i < 130; i++)
        {
            var entry = AnalysisHistoryEntry.FromResult(SampleResults.Create("doc" + i), null, 20) with
            {
                AnalyzedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(i)
            };
            await service.AddAsync(entry);
        }

        Assert.Equal(AnalysisRules.MaxHistoryEntries, service.Entries.Count);
        /* Newest first. */
        Assert.Equal("doc129", service.Entries[0].DocumentName);
        Assert.Equal("doc30", service.Entries[^1].DocumentName);

        var reloaded = await new HistoryService(repository, logger).LoadAsync();
        Assert.Equal(AnalysisRules.MaxHistoryEntries, reloaded.Value.Count);
    }

    [Fact]
    public async Task History_CorruptedFile_IsClearedWithBackup()
    {
        using var workspace = new TempWorkspace();
        workspace.WriteAllText("history.json", "[not-an-object]", new System.Text.UTF8Encoding(false));
        var repository = new JsonHistoryRepository(workspace.Paths, new InMemoryLogger());

        var outcome = await repository.LoadAsync();

        Assert.True(outcome.RecoveredFromCorruption);
        Assert.Empty(outcome.Value);
        Assert.NotNull(outcome.BackupPath);
        Assert.True(File.Exists(outcome.BackupPath));
    }

    [Fact]
    public async Task History_RemoveAndClear_PersistImmediately()
    {
        using var workspace = new TempWorkspace();
        var logger = new InMemoryLogger();
        var repository = new JsonHistoryRepository(workspace.Paths, logger);
        var service = new HistoryService(repository, logger);
        await service.AddAsync(AnalysisHistoryEntry.FromResult(SampleResults.Create("a"), null, 20));
        await service.AddAsync(AnalysisHistoryEntry.FromResult(SampleResults.Create("b"), null, 20));

        var removed = await service.RemoveAsync(service.Entries[0].Id);
        Assert.True(removed);
        Assert.Single(service.Entries);
        Assert.False(await service.RemoveAsync(Guid.NewGuid()));

        await service.ClearAsync();
        Assert.Empty(service.Entries);

        var reloaded = await new HistoryService(repository, logger).LoadAsync();
        Assert.Empty(reloaded.Value);
    }

    [Fact]
    public async Task History_StoresNoDocumentText()
    {
        using var workspace = new TempWorkspace();
        var repository = new JsonHistoryRepository(workspace.Paths, new InMemoryLogger());
        var entry = AnalysisHistoryEntry.FromResult(SampleResults.Create(), null, 20);
        await repository.SaveAsync(new[] { entry });

        var json = await File.ReadAllTextAsync(workspace.Paths.HistoryFile, System.Text.Encoding.UTF8);

        Assert.DoesNotContain("statistics.word\":", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("content", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"schemaVersion\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_TopWordsAreCapped()
    {
        using var workspace = new TempWorkspace();
        var repository = new JsonHistoryRepository(workspace.Paths, new InMemoryLogger());
        var words = Enumerable.Range(0, 60)
            .Select(index => new WordFrequency
            {
                Word = "word" + index,
                NormalizedWord = "word" + index,
                Count = 60 - index,
                Percentage = index,
                Rank = index + 1
            })
            .ToArray();
        var result = SampleResults.Create() with { TopWords = words };
        var entry = AnalysisHistoryEntry.FromResult(result, null, AnalysisRules.MaxHistoryTopWords);

        await repository.SaveAsync(new[] { entry });
        var loaded = await repository.LoadAsync();

        Assert.Equal(AnalysisRules.MaxHistoryTopWords, Assert.Single(loaded.Value).TopWords.Count);
    }

    [Fact]
    public async Task SettingsService_LoadAppliesSanitisationAndRaisesChanged()
    {
        using var workspace = new TempWorkspace();
        var logger = new InMemoryLogger();
        var repository = new JsonSettingsRepository(workspace.Paths, logger);
        var service = new SettingsService(repository, logger);
        var changed = 0;
        service.Changed += (_, _) => changed++;

        await repository.SaveAsync(new AppSettings { TopCount = 900, FontSize = 2 });
        var outcome = await service.LoadAsync();

        Assert.True(service.IsLoaded);
        Assert.False(outcome.RecoveredFromCorruption);
        Assert.Equal(AnalysisRules.MaxTopCount, service.Current.TopCount);
        Assert.Equal(AnalysisRules.MinFontSize, service.Current.FontSize);
        Assert.Equal(1, changed);
    }
}
