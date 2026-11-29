using System.Diagnostics;
using System.Text;
using System.Text.Json;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Infrastructure.Native;

/// <summary>
/// P/Invoke implementation of <see cref="ITextAnalyzer"/>.
/// <list type="bullet">
/// <item>Verifies the native API version once, on first use.</item>
/// <item>Passes UTF-8 buffers with explicit lengths and never a managed string.</item>
/// <item>Copies the response out of unmanaged memory and always releases it with
/// <c>ts_free_buffer</c>, including on parse failures.</item>
/// <item>Runs the synchronous native call on a thread pool thread so the UI stays responsive.</item>
/// </list>
/// </summary>
public sealed class NativeTextAnalyzer : ITextAnalyzer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false
    };

    private static readonly JsonSerializerOptions OutgoingJsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IClock _clock;
    private readonly IAppLogger _logger;
    private readonly Lazy<NativeEngineInfo> _engineInfo;

    public NativeTextAnalyzer(IClock clock, IAppLogger logger)
    {
        _clock = clock;
        _logger = logger;
        _engineInfo = new Lazy<NativeEngineInfo>(LoadEngineInfo, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public NativeEngineInfo EngineInfo => _engineInfo.Value;

    public Task<TextAnalysisResult> AnalyzeAsync(string text, AnalysisOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);

        /* The native call is synchronous and CPU bound: keep it off the caller thread. */
        return Task.Run(() => AnalyzeCore(text, options, cancellationToken), cancellationToken);
    }

    /// <summary>Number of buffers currently owned by the native DLL (diagnostics/tests).</summary>
    public static ulong OutstandingNativeAllocations
    {
        get
        {
            try
            {
                return NativeApi.ts_debug_outstanding_allocations();
            }
            catch (Exception exception) when (IsNativeLoadFailure(exception))
            {
                return 0;
            }
        }
    }

    private TextAnalysisResult AnalyzeCore(string text, AnalysisOptions options,
        CancellationToken cancellationToken)
    {
        var engine = EngineInfo;
        cancellationToken.ThrowIfCancellationRequested();

        var optionsJson = BuildOptionsJson(options);
        var inputBytes = Encoding.UTF8.GetBytes(text);
        if (inputBytes.LongLength > AnalysisRules.MaxInputBytes)
        {
            throw new TextScopeException(AppErrorCode.DocumentTooLarge,
                "UTF-8 payload exceeds the analysis limit.", null, AnalysisRules.MaxInputBytes / (1024 * 1024));
        }

        var optionBytes = Encoding.UTF8.GetBytes(optionsJson);

        var stopwatch = Stopwatch.StartNew();
        var nativeResponse = InvokeNative(inputBytes, optionBytes);
        var payload = ReadPayload(nativeResponse, out var status);
        stopwatch.Stop();
        var duration = stopwatch.Elapsed;

        if (status != NativeApi.Ok)
        {
            throw CreateStatusException(status, payload, engine);
        }

        var response = Deserialize(payload);
        if (response is null)
        {
            throw new TextScopeException(AppErrorCode.NativeInternalError,
                "The native engine returned an empty response.");
        }

        if (response.SchemaVersion > AnalysisRules.NativeSchemaVersion)
        {
            throw new TextScopeException(AppErrorCode.NativeApiIncompatible,
                $"Native response schema version {response.SchemaVersion} is not supported.", null,
                AnalysisRules.NativeApiVersion);
        }

        if (!response.Success)
        {
            throw CreateStatusException(NativeApi.InternalError,
                response.Error?.Message ?? "The native engine reported a failure.", engine);
        }

        var statistics = response.Statistics ?? throw new TextScopeException(
            AppErrorCode.NativeInternalError, "The native response has no statistics block.");

        var words = (response.TopWords ?? new List<NativeWordDto>())
            .Where(word => !string.IsNullOrEmpty(word.Word))
            .Select(word => new WordFrequency
            {
                Word = word.Word!,
                NormalizedWord = string.IsNullOrEmpty(word.NormalizedWord) ? word.Word! : word.NormalizedWord,
                Count = word.Count,
                Percentage = word.Percentage,
                Rank = word.Rank
            })
            .ToArray();

        var result = new TextAnalysisResult
        {
            Statistics = new TextStatistics
            {
                Characters = statistics.Characters,
                CharactersWithoutWhitespace = statistics.CharactersWithoutWhitespace,
                Words = statistics.Words,
                Lines = statistics.Lines,
                Paragraphs = statistics.Paragraphs,
                SentencesEstimate = statistics.SentencesEstimate,
                AverageWordLength = statistics.AverageWordLength,
                ReadingTimeMinutes = statistics.ReadingTimeMinutes
            },
            TopWords = words,
            FrequencyDenominator = response.FrequencyDenominator,
            Options = options.ToPersistable(),
            Engine = engine,
            AnalyzedAt = _clock.UtcNow,
            Duration = duration
        };

        if (result.TopWords.Count > options.TopCount)
        {
            result = result with { TopWords = result.TopWords.Take(options.TopCount).ToArray() };
        }

        _logger.LogInformation(
            $"Analysis completed: chars={result.Statistics.Characters}, words={result.Statistics.Words}, tokens={result.FrequencyDenominator}, ms={result.Duration.TotalMilliseconds:F0}");
        return result;
    }

    private static NativeCallResult InvokeNative(byte[] inputBytes, byte[] optionBytes)
    {
        var output = IntPtr.Zero;
        ulong outputLength = 0;
        int status;
        unsafe
        {
            fixed (byte* inputPointer = inputBytes)
            fixed (byte* optionPointer = optionBytes)
            {
                try
                {
                    status = NativeApi.ts_analyze_utf8(inputPointer, (ulong)inputBytes.LongLength, optionPointer,
                        (ulong)optionBytes.LongLength, out output, out outputLength);
                }
                catch (Exception exception) when (IsNativeLoadFailure(exception))
                {
                    throw MapLoadFailure(exception);
                }
            }
        }

        return new NativeCallResult(status, output, outputLength);
    }

    private static string ReadPayload(NativeCallResult call, out int status)
    {
        status = call.Status;
        try
        {
            if (call.Output == IntPtr.Zero || call.OutputLength == 0)
            {
                return string.Empty;
            }

            if (call.OutputLength > (ulong)AnalysisRules.MaxNativeResponseBytes)
            {
                throw new TextScopeException(AppErrorCode.NativeInternalError,
                    $"The native response length {call.OutputLength} exceeds the safety limit.");
            }

            var bytes = new byte[call.OutputLength];
            System.Runtime.InteropServices.Marshal.Copy(call.Output, bytes, 0, bytes.Length);
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new TextScopeException(AppErrorCode.NativeInternalError,
                "The native response is not valid UTF-8.", exception);
        }
        finally
        {
            if (call.Output != IntPtr.Zero)
            {
                NativeApi.ts_free_buffer(call.Output);
            }
        }
    }

    private static NativeAnalysisResponse? Deserialize(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<NativeAnalysisResponse>(payload, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new TextScopeException(AppErrorCode.NativeInternalError,
                "The native response could not be parsed as JSON: " + exception.Message, exception);
        }
    }

    private TextScopeException CreateStatusException(int status, string payload, NativeEngineInfo engine)
    {
        var technical = payload;
        try
        {
            var error = JsonSerializer.Deserialize<NativeAnalysisResponse>(payload, JsonOptions);
            if (error?.Error?.Message is { Length: > 0 } message)
            {
                technical = $"{error.Error.Code}: {message}";
            }
        }
        catch (JsonException)
        {
            /* Keep the raw payload as the diagnostic message. */
        }

        var code = status switch
        {
            NativeApi.InvalidArgument => AppErrorCode.NativeInvalidArgument,
            NativeApi.InvalidUtf8 => AppErrorCode.NativeInvalidUtf8,
            NativeApi.InputTooLarge => AppErrorCode.DocumentTooLarge,
            NativeApi.InvalidOptions => AppErrorCode.NativeInvalidOptions,
            NativeApi.OutOfMemory => AppErrorCode.NativeOutOfMemory,
            _ => AppErrorCode.NativeInternalError
        };

        _logger.LogError($"Native analysis failed with status {status} ({engine.Name} {engine.Version}): {technical}");
        return code == AppErrorCode.DocumentTooLarge
            ? new TextScopeException(code, technical, null, AnalysisRules.MaxInputBytes / (1024 * 1024))
            : new TextScopeException(code, technical);
    }

    private static NativeEngineInfo LoadEngineInfo()
    {
        uint apiVersion;
        try
        {
            var status = NativeApi.ts_get_api_version(out apiVersion);
            if (status != NativeApi.Ok)
            {
                throw new TextScopeException(AppErrorCode.NativeLibraryMissing,
                    $"ts_get_api_version returned status {status}.");
            }
        }
        catch (Exception exception) when (IsNativeLoadFailure(exception))
        {
            throw MapLoadFailure(exception);
        }

        if (apiVersion != AnalysisRules.NativeApiVersion)
        {
            throw new TextScopeException(AppErrorCode.NativeApiIncompatible,
                $"Native API version {apiVersion} does not match the expected {AnalysisRules.NativeApiVersion}.",
                null, AnalysisRules.NativeApiVersion);
        }

        IntPtr buffer = IntPtr.Zero;
        ulong length = 0;
        try
        {
            var status = NativeApi.ts_get_engine_info(out buffer, out length);
            if (status != NativeApi.Ok || buffer == IntPtr.Zero || length == 0 ||
                length > (ulong)AnalysisRules.MaxNativeResponseBytes)
            {
                throw new TextScopeException(AppErrorCode.NativeInternalError,
                    $"ts_get_engine_info failed with status {status}.");
            }

            var bytes = new byte[length];
            System.Runtime.InteropServices.Marshal.Copy(buffer, bytes, 0, bytes.Length);
            var dto = JsonSerializer.Deserialize<NativeEngineDto>(new UTF8Encoding(false).GetString(bytes),
                JsonOptions);
            if (dto is null)
            {
                throw new TextScopeException(AppErrorCode.NativeInternalError,
                    "ts_get_engine_info returned an empty document.");
            }

            return new NativeEngineInfo
            {
                Name = dto.Name ?? "TextScope.Native",
                Version = dto.Version ?? "unknown",
                ApiVersion = dto.ApiVersion,
                UnicodeLibrary = dto.UnicodeLibrary ?? "unknown",
                UnicodeVersion = dto.UnicodeVersion ?? string.Empty
            };
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                NativeApi.ts_free_buffer(buffer);
            }
        }
    }

    internal static string BuildOptionsJson(AnalysisOptions options)
    {
        var dto = new NativeOptionsDto
        {
            SchemaVersion = AnalysisRules.NativeSchemaVersion,
            TopCount = options.TopCount,
            MinimumFrequency = options.MinimumFrequency,
            ExcludeStopWords = options.ExcludeStopWords,
            StopWordLanguage = StopWordLanguages.ToCode(options.StopWordLanguage),
            StopWords = options.ExcludeStopWords ? options.StopWords : Array.Empty<string>(),
            ReadingSpeedWordsPerMinute = options.ReadingSpeedWordsPerMinute,
            Locale = options.Locale
        };

        return JsonSerializer.Serialize(dto, OutgoingJsonOptions);
    }

    /// <summary>Maps a loader failure to the user facing error code (used by the tests).</summary>
    internal static TextScopeException MapLoadFailure(Exception exception)
    {
        return new TextScopeException(AppErrorCode.NativeLibraryMissing,
            "TextScope.Native.dll could not be loaded or has no expected exports.", exception);
    }

    private static bool IsNativeLoadFailure(Exception exception)
    {
        return exception is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException;
    }

    private readonly record struct NativeCallResult(int Status, IntPtr Output, ulong OutputLength);
}
