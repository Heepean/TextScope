using TextScope.Application.Localization;
using TextScope.Application.Services;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure.Files;
using TextScope.Infrastructure.Logging;
using TextScope.Infrastructure.Persistence;
using Xunit;

namespace TextScope.UnitTests;

public sealed class TextAnalysisServiceTests
{
    private sealed class Harness : IDisposable
    {
        public TempWorkspace Workspace { get; } = new();

        public FakeClock Clock { get; } = new();

        public InMemoryLogger Logger { get; } = new();

        public StubTextAnalyzer Analyzer { get; }

        public JsonSettingsRepository SettingsRepository { get; }

        public SettingsService SettingsService { get; }

        public HistoryService HistoryService { get; }

        public StubStopWordProvider StopWords { get; } = new("the", "and", "белый");

        public TextAnalysisService Service { get; }

        public Harness(Func<string, AnalysisOptions, TextAnalysisResult>? analyzer = null)
            : this(new StubTextAnalyzer(analyzer ?? ((_, _) => SampleResults.Create())))
        {
        }

        public Harness(StubTextAnalyzer analyzer)
        {
            Analyzer = analyzer;
            SettingsRepository = new JsonSettingsRepository(Workspace.Paths, Logger);
            SettingsService = new SettingsService(SettingsRepository, Logger);
            HistoryService = new HistoryService(new JsonHistoryRepository(Workspace.Paths, Logger), Logger);
            Service = new TextAnalysisService(Analyzer, StopWords, HistoryService, SettingsService, Logger);
        }

        public void Dispose()
        {
            Service.Dispose();
            HistoryService.Dispose();
            SettingsService.Dispose();
            Workspace.Dispose();
        }
    }

    [Fact]
    public async Task AnalyzeAsync_ReturnsEngineResultAndRecordsHistory()
    {
        using var harness = new Harness();
        await harness.SettingsService.LoadAsync();

        var result = await harness.Service.AnalyzeAsync("Alpha beta", AnalysisOptions.Default);

        Assert.Equal(18, result.Statistics.Characters);
        Assert.Equal(harness.Clock.UtcNow, result.AnalyzedAt);
        Assert.Single(harness.HistoryService.Entries);
        Assert.Equal(result.Statistics.Words, harness.HistoryService.Entries[0].Statistics.Words);
    }

    [Fact]
    public async Task AnalyzeAsync_ResolvesStopWordsOnlyWhenExclusionIsEnabled()
    {
        using var harness = new Harness();
        await harness.SettingsService.LoadAsync();

        var disabled = AnalysisOptions.Default with { ExcludeStopWords = false };
        await harness.Service.AnalyzeAsync("text", disabled);
        Assert.Equal(0, harness.StopWords.CallCount);
        Assert.Empty(harness.Analyzer.LastOptions!.StopWords);

        var enabled = AnalysisOptions.Default with
        {
            ExcludeStopWords = true,
            StopWordLanguage = StopWordLanguage.English
        };
        await harness.Service.AnalyzeAsync("text", enabled);
        Assert.Equal(1, harness.StopWords.CallCount);
        Assert.Equal(3, harness.Analyzer.LastOptions!.StopWords.Count);
    }

    [Fact]
    public async Task AnalyzeAsync_ClampsInvalidOptionsInsteadOfFailing()
    {
        using var harness = new Harness();
        await harness.SettingsService.LoadAsync();
        var options = AnalysisOptions.Default with
        {
            TopCount = 5000,
            ReadingSpeedWordsPerMinute = 1
        };

        await harness.Service.AnalyzeAsync("text", options);

        Assert.Equal(AnalysisRules.MaxTopCount, harness.Analyzer.LastOptions!.TopCount);
        Assert.Equal(AnalysisRules.MinReadingSpeed, harness.Analyzer.LastOptions.ReadingSpeedWordsPerMinute);
    }

    [Fact]
    public async Task AnalyzeAsync_RejectsDocumentsOverTheLimitWithoutCallingTheEngine()
    {
        using var harness = new Harness();
        await harness.SettingsService.LoadAsync();
        var huge = new string('a', (int)AnalysisRules.MaxInputBytes + 1);

        var exception = await Assert.ThrowsAsync<TextScopeException>(
            () => harness.Service.AnalyzeAsync(huge, AnalysisOptions.Default));

        Assert.Equal(AppErrorCode.DocumentTooLarge, exception.Code);
        Assert.Equal(0, harness.Analyzer.CallCount);
    }

    [Fact]
    public async Task AnalyzeAsync_RejectsParallelCalls()
    {
        var gate = new TaskCompletionSource();
        using var harness = new Harness(new StubTextAnalyzer(async (_, _) =>
        {
            await gate.Task.ConfigureAwait(false);
            return SampleResults.Create();
        }));
        await harness.SettingsService.LoadAsync();

        var first = harness.Service.AnalyzeAsync("text", AnalysisOptions.Default);
        var exception = await Assert.ThrowsAsync<TextScopeException>(
            () => harness.Service.AnalyzeAsync("text", AnalysisOptions.Default));
        Assert.Equal(AppErrorCode.AnalysisInProgress, exception.Code);

        gate.SetResult();
        await first;
    }

    [Fact]
    public async Task AnalyzeAsync_HistoryFailureDoesNotFailTheAnalysis()
    {
        using var harness = new Harness();
        await harness.SettingsService.LoadAsync();
        /* Replace the history file with a directory so saving fails. */
        harness.Workspace.Paths.EnsureCreated();
        Directory.CreateDirectory(harness.Workspace.Paths.HistoryFile);

        var result = await harness.Service.AnalyzeAsync("Alpha beta", AnalysisOptions.Default);

        Assert.Equal(18, result.Statistics.Characters);
        Assert.Contains(harness.Logger.Messages,
            message => message.StartsWith("ERROR", StringComparison.Ordinal) && message.Contains("history"));
    }

    [Fact]
    public async Task AnalyzeAsync_RecordsDocumentPathOnlyWhenAllowed()
    {
        using var harness = new Harness();
        await harness.SettingsService.LoadAsync();
        var document = new TextDocument();
        document.AttachFile(@"C:\docs\note.txt", "note.txt", "Alpha beta", TextEncodingKind.Utf8NoBom,
            harness.Clock.UtcNow);

        await harness.Service.AnalyzeAsync("Alpha beta", AnalysisOptions.Default, document);
        Assert.Equal("note.txt", harness.HistoryService.Entries[0].DocumentName);
        Assert.Null(harness.HistoryService.Entries[0].DocumentPath);

        await harness.SettingsService.SaveAsync(
            harness.SettingsService.Current with { StoreDocumentPathInHistory = true });
        await harness.Service.AnalyzeAsync("Alpha beta", AnalysisOptions.Default, document);
        Assert.Equal(@"C:\docs\note.txt", harness.HistoryService.Entries[0].DocumentPath);
    }
}

public sealed class DocumentServiceTests
{
    private static DocumentService Create(TempWorkspace workspace, FakeClock clock, InMemoryLogger logger) =>
        new(new TextFileService(clock), clock, logger);

    [Fact]
    public void NewDocument_IsUntitledAndUnmodified()
    {
        using var workspace = new TempWorkspace();
        var service = Create(workspace, new FakeClock(), new InMemoryLogger());
        service.Current.SetDisplayName("Doc 1");

        Assert.Equal("Doc 1", service.Current.DisplayName);
        Assert.False(service.Current.IsModified);
        Assert.False(service.HasUnsavedChanges);

        service.Current.Text = "hello";
        Assert.True(service.HasUnsavedChanges);
        Assert.Equal("Doc 1 *", service.Current.Title);
    }

    [Fact]
    public void ReplaceWithNew_UsesTheProvidedDisplayNameAndAllocatesNumbers()
    {
        using var workspace = new TempWorkspace();
        var service = Create(workspace, new FakeClock(), new InMemoryLogger());

        Assert.Equal(1, service.AllocateUntitledNumber());
        Assert.Equal(2, service.AllocateUntitledNumber());

        service.ReplaceWithNew("Doc 2");
        Assert.Equal("Doc 2", service.Current.DisplayName);
        Assert.False(service.Current.HasPath);
        Assert.False(service.Current.IsModified);
    }

    [Fact]
    public async Task ReplaceWithFileAsync_LoadsTextAndPath()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("doc.txt");
        await File.WriteAllTextAsync(path, "Содержимое", new System.Text.UTF8Encoding(false));
        var service = Create(workspace, new FakeClock(), new InMemoryLogger());

        var loaded = await service.ReplaceWithFileAsync(path);

        Assert.Equal("Содержимое", loaded.Text);
        Assert.Equal("doc.txt", service.Current.DisplayName);
        Assert.Equal(path, service.Current.FilePath);
        Assert.False(service.HasUnsavedChanges);
    }

    [Fact]
    public async Task SaveAsync_WithoutPath_Throws()
    {
        using var workspace = new TempWorkspace();
        var service = Create(workspace, new FakeClock(), new InMemoryLogger());

        var exception = await Assert.ThrowsAsync<TextScopeException>(() => service.SaveAsync());
        Assert.Equal(AppErrorCode.SaveFailed, exception.Code);
    }

    [Fact]
    public async Task SaveAsAsync_WritesFileAndClearsModifiedFlag()
    {
        using var workspace = new TempWorkspace();
        var clock = new FakeClock();
        var service = Create(workspace, clock, new InMemoryLogger());
        service.Current.Text = "saved text";
        var path = workspace.File("out.txt");

        await service.SaveAsAsync(path);

        Assert.Equal("saved text", await File.ReadAllTextAsync(path));
        Assert.False(service.Current.IsModified);
        Assert.Equal("out.txt", service.Current.DisplayName);
        Assert.Equal(clock.UtcNow, service.Current.LastSavedUtc);
    }

    [Fact]
    public async Task SaveAsync_UsesTheExistingPath()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("doc.txt");
        await File.WriteAllTextAsync(path, "first", new System.Text.UTF8Encoding(false));
        var service = Create(workspace, new FakeClock(), new InMemoryLogger());
        await service.ReplaceWithFileAsync(path);

        service.Current.Text = "second";
        await service.SaveAsync();

        Assert.Equal("second", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public void ResetEditorContent_MarksTheDocumentModified()
    {
        using var workspace = new TempWorkspace();
        var service = Create(workspace, new FakeClock(), new InMemoryLogger());
        service.Current.Text = "text";

        service.ResetEditorContent();

        Assert.Equal(string.Empty, service.Current.Text);
        Assert.True(service.HasUnsavedChanges);
    }
}

public sealed class LocalizationTests
{
    [Fact]
    public void EveryErrorCodeHasALocalisedMessage()
    {
        foreach (var code in Enum.GetValues<AppErrorCode>())
        {
            var message = ErrorMessages.For(code);
            Assert.False(string.IsNullOrWhiteSpace(message));
            Assert.NotEqual(code.ToString(), message);
        }
    }

    [Fact]
    public void MessagesWithArgumentsAreFormatted()
    {
        var message = ErrorMessages.For(AppErrorCode.FileNotFound, new object[] { "missing.txt" });
        Assert.Contains("missing.txt", message, StringComparison.Ordinal);
        Assert.DoesNotContain("{0}", message, StringComparison.Ordinal);
    }

    [Fact]
    public void TextScopeExceptionsMapToTheirCode()
    {
        var exception = new TextScopeException(AppErrorCode.AccessDenied, "technical", null, "secret.txt");
        var message = ErrorMessages.ForException(exception);

        Assert.Contains("secret.txt", message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownExceptionsUseTheGenericMessage()
    {
        var message = ErrorMessages.ForException(new InvalidOperationException("boom"));
        Assert.Equal(ErrorMessages.For(AppErrorCode.Unknown), message);
        Assert.DoesNotContain("boom", message, StringComparison.Ordinal);
    }
}
