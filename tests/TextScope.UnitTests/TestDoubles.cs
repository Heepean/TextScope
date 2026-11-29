using System.Text;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure;

namespace TextScope.UnitTests;

/// <summary>Deterministic clock for the tests.</summary>
internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
}

/// <summary>Logger that keeps everything in memory.</summary>
internal sealed class InMemoryLogger : IAppLogger
{
    public List<string> Messages { get; } = new();

    public string LogFilePath => "(in-memory)";

    public void LogInformation(string message) => Messages.Add("INFO " + message);

    public void LogWarning(string message, Exception? exception = null) =>
        Messages.Add("WARN " + message + (exception is null ? string.Empty : " | " + exception.Message));

    public void LogError(string message, Exception? exception = null) =>
        Messages.Add("ERROR " + message + (exception is null ? string.Empty : " | " + exception.Message));
}

/// <summary>Text analyser stub: records calls and returns a caller supplied result.</summary>
internal sealed class StubTextAnalyzer : ITextAnalyzer
{
    private readonly Func<string, AnalysisOptions, Task<TextAnalysisResult>> _factory;

    public StubTextAnalyzer(Func<string, AnalysisOptions, TextAnalysisResult> factory)
        : this((text, options) => Task.FromResult(factory(text, options)))
    {
    }

    public StubTextAnalyzer(Func<string, AnalysisOptions, Task<TextAnalysisResult>> factory)
    {
        _factory = factory;
    }

    public NativeEngineInfo EngineInfo { get; } = new()
    {
        Name = "TextScope.Native",
        Version = "1.0.0",
        ApiVersion = 1,
        UnicodeLibrary = "ICU",
        UnicodeVersion = "79.1"
    };

    public string? LastText { get; private set; }

    public AnalysisOptions? LastOptions { get; private set; }

    public int CallCount { get; private set; }

    public Task<TextAnalysisResult> AnalyzeAsync(string text, AnalysisOptions options,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        LastText = text;
        LastOptions = options;
        return _factory(text, options);
    }
}

/// <summary>Stop word provider with fixed lists.</summary>
internal sealed class StubStopWordProvider : IStopWordProvider
{
    public StubStopWordProvider(params string[] words)
    {
        Words = words;
    }

    public IReadOnlyList<string> Words { get; }

    public int CallCount { get; private set; }

    public IReadOnlyList<StopWordLanguage> AvailableLanguages { get; } = new[] { StopWordLanguage.English };

    public Task<IReadOnlyList<string>> GetStopWordsAsync(StopWordLanguage language,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        return Task.FromResult<IReadOnlyList<string>>(Words);
    }
}

/// <summary>Isolated directory tree with the application data paths pointing into it.</summary>
internal sealed class TempWorkspace : IDisposable
{
    public TempWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "TextScopeTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Paths = new AppDataPaths(Root);
    }

    public string Root { get; }

    public AppDataPaths Paths { get; }

    public string File(string name) => Path.Combine(Root, name);

    public void WriteAllBytes(string name, byte[] bytes) => System.IO.File.WriteAllBytes(File(name), bytes);

    public void WriteAllText(string name, string content, Encoding encoding) =>
        System.IO.File.WriteAllText(File(name), content, encoding);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch (IOException)
        {
            /* Best effort cleanup. */
        }
        catch (UnauthorizedAccessException)
        {
            /* Best effort cleanup. */
        }
    }
}

internal static class SampleResults
{
    public static TextAnalysisResult Create(string documentName = "sample.txt", long words = 3) => new()
    {
        Statistics = new TextStatistics
        {
            Characters = 18,
            CharactersWithoutWhitespace = 15,
            Words = words,
            Lines = 1,
            Paragraphs = 1,
            SentencesEstimate = 1,
            AverageWordLength = 3.5,
            ReadingTimeMinutes = 1
        },
        TopWords = new[]
        {
            new WordFrequency { Word = "Alpha", NormalizedWord = "alpha", Count = 2, Percentage = 66.6667, Rank = 1 },
            new WordFrequency { Word = "beta", NormalizedWord = "beta", Count = 1, Percentage = 33.3333, Rank = 2 }
        },
        Options = AnalysisOptions.Default,
        Engine = new NativeEngineInfo
        {
            Name = "TextScope.Native",
            Version = "1.0.0",
            ApiVersion = 1,
            UnicodeLibrary = "ICU",
            UnicodeVersion = "79.1"
        },
        FrequencyDenominator = words,
        AnalyzedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
        Duration = TimeSpan.FromMilliseconds(12),
        DocumentName = documentName
    };
}
