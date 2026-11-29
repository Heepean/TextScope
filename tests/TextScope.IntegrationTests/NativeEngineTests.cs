using System.Runtime.InteropServices;
using System.Text;
using TextScope.Application.Services;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure;
using TextScope.Infrastructure.Native;
using TextScope.Infrastructure.Persistence;
using TextScope.Infrastructure.Resources;
using Xunit;

namespace TextScope.IntegrationTests;

/// <summary>
/// Exercises the real chain C# -> P/Invoke -> TextScope.Native.dll -> ICU. These tests fail if
/// the DLL, the ICU runtime or the ABI contract are broken.
/// </summary>
public sealed class NativeEngineTests
{
    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    private sealed class Logger : IAppLogger
    {
        public List<string> Messages { get; } = new();

        public string LogFilePath => "(test)";

        public void LogInformation(string message) => Messages.Add(message);

        public void LogWarning(string message, Exception? exception = null) => Messages.Add(message);

        public void LogError(string message, Exception? exception = null) => Messages.Add(message);
    }

    private static NativeTextAnalyzer CreateAnalyzer(out Logger logger)
    {
        logger = new Logger();
        return new NativeTextAnalyzer(new Clock(), logger);
    }

    [Fact]
    public void NativeLibrary_AndIcuRuntimeAreDeployed()
    {
        var directory = AppContext.BaseDirectory;
        Assert.True(File.Exists(Path.Combine(directory, "TextScope.Native.dll")),
            $"TextScope.Native.dll was not found in {directory}");
        Assert.NotEmpty(Directory.GetFiles(directory, "icuuc*.dll"));
        Assert.NotEmpty(Directory.GetFiles(directory, "icudt*.dll"));
    }

    [Fact]
    public void ApiVersion_IsDecodedCorrectly()
    {
        var status = NativeApi.ts_get_api_version(out var version);

        Assert.Equal(NativeApi.Ok, status);
        Assert.Equal(AnalysisRules.NativeApiVersion, (int)version);
    }

    [Fact]
    public void EngineInfo_IsParsedIntoTheModel()
    {
        var analyzer = CreateAnalyzer(out _);

        Assert.Equal("TextScope.Native", analyzer.EngineInfo.Name);
        Assert.Equal("1.0.0", analyzer.EngineInfo.Version);
        Assert.Equal(AnalysisRules.NativeApiVersion, analyzer.EngineInfo.ApiVersion);
        Assert.Equal("ICU", analyzer.EngineInfo.UnicodeLibrary);
        Assert.False(string.IsNullOrWhiteSpace(analyzer.EngineInfo.UnicodeVersion));
    }

    [Fact]
    public async Task AnalyzeAsync_ComputesStatisticsForAsciiText()
    {
        var analyzer = CreateAnalyzer(out _);

        var result = await analyzer.AnalyzeAsync("Hello world", AnalysisOptions.Default);

        Assert.Equal(11, result.Statistics.Characters);
        Assert.Equal(10, result.Statistics.CharactersWithoutWhitespace);
        Assert.Equal(2, result.Statistics.Words);
        Assert.Equal(1, result.Statistics.Lines);
        Assert.Equal(1, result.Statistics.Paragraphs);
        Assert.Equal(1, result.Statistics.SentencesEstimate);
        Assert.Equal(5.0, result.Statistics.AverageWordLength, 3);
        Assert.Equal(1, result.Statistics.ReadingTimeMinutes);
        Assert.Equal(2, result.TopWords.Count);
        Assert.Equal(2, result.FrequencyDenominator);
        Assert.Equal("TextScope.Native", result.Engine.Name);
    }

    [Theory]
    [InlineData("Привет мир", 2)]
    [InlineData("中文测试", 1)]
    [InlineData("مرحبا بالعالم", 2)]
    [InlineData("שלום עולם", 2)]
    [InlineData("Γειά σου", 2)]
    [InlineData("한국어 텍스트", 2)]
    [InlineData("สวัสดีชาวโลก", 1)]
    public async Task AnalyzeAsync_HandlesEveryRequiredScript(string text, int minimumWords)
    {
        var analyzer = CreateAnalyzer(out _);

        var result = await analyzer.AnalyzeAsync(text, AnalysisOptions.Default);

        Assert.True(result.Statistics.Words >= minimumWords,
            $"expected at least {minimumWords} words, got {result.Statistics.Words}");
        Assert.True(result.Statistics.Characters > 0);
    }

    [Fact]
    public async Task AnalyzeAsync_RoundTripsEmojiAndCombiningMarks()
    {
        var analyzer = CreateAnalyzer(out _);
        const string text = "a\uD83D\uDE00e\u0301 b";

        var result = await analyzer.AnalyzeAsync(text, AnalysisOptions.Default);

        Assert.Equal(6, result.Statistics.Characters); /* a, emoji, e, combining acute, space, b */
        /* ICU breaks the word around the emoji: "a", "e◌́", "b" */
        Assert.Equal(3, result.Statistics.Words);
    }

    [Fact]
    public async Task AnalyzeAsync_RespectsTopCountAndMinimumFrequency()
    {
        var analyzer = CreateAnalyzer(out _);
        var options = AnalysisOptions.Default with { TopCount = 5, MinimumFrequency = 2 };

        var result = await analyzer.AnalyzeAsync("a a b c d e f g", options);

        Assert.Single(result.TopWords);
        Assert.Equal("a", result.TopWords[0].Word);
        Assert.Equal(8, result.FrequencyDenominator);
    }

    [Fact]
    public async Task AnalyzeAsync_AppliesStopWordsThroughTheAbi()
    {
        var analyzer = CreateAnalyzer(out _);
        var options = AnalysisOptions.Default with
        {
            ExcludeStopWords = true,
            StopWordLanguage = StopWordLanguage.English,
            StopWords = new[] { "the", "and", "a" }
        };

        var result = await analyzer.AnalyzeAsync("the cat and the dog a bird", options);

        Assert.Equal(7, result.Statistics.Words); /* the cat and the dog a bird */
        Assert.Equal(3, result.FrequencyDenominator); /* cat, dog, bird */
        Assert.DoesNotContain(result.TopWords, word => word.NormalizedWord is "the" or "and" or "a");
    }

    [Fact]
    public async Task AnalyzeAsync_LargeDocumentIsProcessed()
    {
        var analyzer = CreateAnalyzer(out _);
        var builder = new StringBuilder(2_000_000);
        while (builder.Length < 1_000_000)
        {
            builder.Append("the quick brown fox jumps over the lazy dog. ");
        }

        var result = await analyzer.AnalyzeAsync(builder.ToString(), AnalysisOptions.Default);

        Assert.True(result.Statistics.Words > 100_000);
        Assert.True(result.Duration > TimeSpan.Zero);
    }

    [Fact]
    public async Task AnalyzeAsync_ParallelCallsAreIsolatedAndLeakFree()
    {
        var analyzer = CreateAnalyzer(out var logger);
        Assert.Equal("ICU", analyzer.EngineInfo.UnicodeLibrary);

        var tasks = Enumerable.Range(0, 12)
            .Select(index => analyzer.AnalyzeAsync(new string('a', index + 1) + " bc", AnalysisOptions.Default))
            .ToArray();
        var results = await Task.WhenAll(tasks);

        for (var i = 0; i < results.Length; i++)
        {
            Assert.Equal(2, results[i].Statistics.Words); /* "<letters> bc" */
            Assert.Equal(i + 4, results[i].Statistics.Characters); /* (i + 1) letters + " bc" */
        }

        for (var i = 0; i < 20; i++)
        {
            await analyzer.AnalyzeAsync("leak check " + i, AnalysisOptions.Default);
        }

        Assert.Equal(0ul, NativeTextAnalyzer.OutstandingNativeAllocations);
        Assert.NotEmpty(logger.Messages);
    }

    [Fact]
    public void Abi_InvalidUtf8_ReturnsDocumentedStatusAndErrorDocument()
    {
        var bytes = new byte[] { 0xC3, 0x28 };

        unsafe
        {
            fixed (byte* input = bytes)
            {
                var status = NativeApi.ts_analyze_utf8(input, (ulong)bytes.Length, null, 0, out var output,
                    out var length);
                Assert.Equal(NativeApi.InvalidUtf8, status);
                Assert.NotEqual(IntPtr.Zero, output);
                var json = CopyAndFree(output, length);
                Assert.Contains("\"success\":false", json, StringComparison.Ordinal);
                Assert.Contains("INVALID_UTF8", json, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Abi_InvalidOptions_ReturnsInvalidOptions()
    {
        var input = Encoding.UTF8.GetBytes("text");
        var options = Encoding.UTF8.GetBytes("{\"topCount\":9999}");

        unsafe
        {
            fixed (byte* inputPointer = input)
            fixed (byte* optionsPointer = options)
            {
                var status = NativeApi.ts_analyze_utf8(inputPointer, (ulong)input.Length, optionsPointer,
                    (ulong)options.Length, out var output, out var length);
                Assert.Equal(NativeApi.InvalidOptions, status);
                Assert.NotEqual(IntPtr.Zero, output);
                var json = CopyAndFree(output, length);
                Assert.Contains("INVALID_OPTIONS", json, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Abi_NullArguments_AreRejectedAndFreeIsSafe()
    {
        unsafe
        {
            var status = NativeApi.ts_analyze_utf8(null, 10, null, 0, out var output, out _);
            Assert.Equal(NativeApi.InvalidArgument, status);
            if (output != IntPtr.Zero)
            {
                NativeApi.ts_free_buffer(output);
            }
        }

        NativeApi.ts_free_buffer(IntPtr.Zero);
        Assert.Equal(0ul, NativeTextAnalyzer.OutstandingNativeAllocations);
    }

    [Fact]
    public void Abi_InputOverTheLimit_IsRejected()
    {
        var payload = new byte[AnalysisRules.MaxInputBytes + 1];
        unsafe
        {
            fixed (byte* input = payload)
            {
                var status = NativeApi.ts_analyze_utf8(input, (ulong)payload.Length, null, 0, out var output,
                    out _);
                Assert.Equal(NativeApi.InputTooLarge, status);
                if (output != IntPtr.Zero)
                {
                    NativeApi.ts_free_buffer(output);
                }
            }
        }
    }

    [Fact]
    public void LoadFailureMapping_ReportsMissingLibrary()
    {
        var exception = NativeTextAnalyzer.MapLoadFailure(new DllNotFoundException("TextScope.Native.dll"));

        Assert.Equal(AppErrorCode.NativeLibraryMissing, exception.Code);
        Assert.IsType<DllNotFoundException>(exception.InnerException);
    }

    [Fact]
    public async Task TextAnalysisService_UsesTheRealEngineEndToEnd()
    {
        using var workspace = new TempDirectory();
        var logger = new Logger();
        var analyzer = new NativeTextAnalyzer(new Clock(), logger);
        var settingsService = new SettingsService(new JsonSettingsRepository(workspace.Paths, logger), logger);
        var historyService = new HistoryService(new JsonHistoryRepository(workspace.Paths, logger), logger);
        var service = new TextAnalysisService(analyzer, new StopWordProvider(), historyService, settingsService,
            logger);
        await settingsService.LoadAsync();

        var result = await service.AnalyzeAsync("The cat and the dog and the bird", AnalysisOptions.Default with
        {
            ExcludeStopWords = true,
            StopWordLanguage = StopWordLanguage.English,
            TopCount = 5
        });

        Assert.Equal(8, result.Statistics.Words); /* The cat and the dog and the bird */
        Assert.Equal(3, result.FrequencyDenominator); /* cat, dog, bird */
        Assert.DoesNotContain(result.TopWords, word => word.NormalizedWord is "the" or "and");
        Assert.Contains(result.TopWords, word => word.NormalizedWord == "cat");
        Assert.Single(historyService.Entries);
    }

    private static string CopyAndFree(IntPtr pointer, ulong length)
    {
        var bytes = new byte[length];
        Marshal.Copy(pointer, bytes, 0, bytes.Length);
        NativeApi.ts_free_buffer(pointer);
        return Encoding.UTF8.GetString(bytes);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Root = Path.Combine(Path.GetTempPath(), "TextScopeIntegration", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            Paths = new AppDataPaths(Root);
        }

        public string Root { get; }

        public AppDataPaths Paths { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                /* best effort */
            }
        }
    }
}
