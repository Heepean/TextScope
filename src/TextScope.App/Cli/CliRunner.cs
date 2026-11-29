using System.IO;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using TextScope.Application.Localization;
using TextScope.Application.Services;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure;

namespace TextScope.App.Cli;

/// <summary>
/// Non-interactive command line mode. It runs the exact same services as the window and is
/// used for automated verification of a published folder, for scripting and for support.
/// <code>
///   TextScope.exe --selftest
///   TextScope.exe --analyze file.txt --out-txt report.txt --out-csv report.csv
/// </code>
/// Exit codes: 0 = success, 2 = native engine unavailable, 3 = invalid arguments,
/// 4 = the operation failed (message printed and logged).
/// </summary>
public static class CliRunner
{
    public const int ExitSuccess = 0;
    public const int ExitNativeUnavailable = 2;
    public const int ExitInvalidArguments = 3;
    public const int ExitOperationFailed = 4;

    public static bool IsCliInvocation(string[] arguments) =>
        arguments.Length > 0 && arguments[0].StartsWith("--", StringComparison.Ordinal);

    public static async Task<int> RunAsync(string[] arguments, IServiceProvider services, IAppLogger logger)
    {
        try
        {
            switch (arguments[0])
            {
                case "--help":
                case "-h":
                    WriteHelp();
                    return ExitSuccess;
                case "--selftest":
                    return RunSelfTest(services);
                case "--analyze":
                    return await RunAnalyzeAsync(arguments, services, logger).ConfigureAwait(false);
                default:
                    Console.Error.WriteLine($"Unknown command: {arguments[0]}");
                    WriteHelp();
                    return ExitInvalidArguments;
            }
        }
        catch (TextScopeException exception)
        {
            var message = ErrorMessages.ForException(exception);
            Console.Error.WriteLine(message);
            logger.LogError("CLI command failed.", exception);
            return exception.Code == AppErrorCode.NativeLibraryMissing ? ExitNativeUnavailable : ExitOperationFailed;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(ErrorMessages.ForException(exception));
            logger.LogError("CLI command failed with an unexpected error.", exception);
            return ExitOperationFailed;
        }
    }

    private static int RunSelfTest(IServiceProvider services)
    {
        var analyzer = services.GetRequiredService<ITextAnalyzer>();
        NativeEngineInfo info;
        try
        {
            info = analyzer.EngineInfo;
        }
        catch (TextScopeException exception)
        {
            Console.Error.WriteLine(ErrorMessages.ForException(exception));
            return ExitNativeUnavailable;
        }

        Console.WriteLine("TextScope self test");
        Console.WriteLine($"  application      : {AnalysisRules.ApplicationName} {AnalysisRules.ApplicationVersion}");
        Console.WriteLine($"  runtime          : .NET {Environment.Version} ({(Environment.Is64BitProcess ? "x64" : "x86")})");
        Console.WriteLine($"  native engine    : {info.Name} {info.Version} (API {info.ApiVersion})");
        Console.WriteLine($"  unicode library  : {info.UnicodeLibrary} {info.UnicodeVersion}");
        Console.WriteLine("  status           : OK");
        return ExitSuccess;
    }

    private static async Task<int> RunAnalyzeAsync(string[] arguments, IServiceProvider services,
        IAppLogger logger)
    {
        var options = ParseAnalyzeArguments(arguments, out var error);
        if (options is null)
        {
            Console.Error.WriteLine(error);
            WriteHelp();
            return ExitInvalidArguments;
        }

        var documentService = services.GetRequiredService<DocumentService>();
        var analysisService = services.GetRequiredService<TextAnalysisService>();
        var reportService = services.GetRequiredService<ReportService>();
        var settingsService = services.GetRequiredService<SettingsService>();
        await settingsService.LoadAsync().ConfigureAwait(false);

        var loaded = await documentService.ReplaceWithFileAsync(options.InputPath, options.Encoding)
            .ConfigureAwait(false);
        logger.LogInformation($"CLI analysis of {Path.GetFileName(options.InputPath)} started.");

        var result = await analysisService.AnalyzeAsync(loaded.Text, options.AnalysisOptions,
            documentService.Current).ConfigureAwait(false);

        if (options.OutputTxt is not null)
        {
            await reportService.ExportAsync(result, ExportFormat.Txt, options.OutputTxt).ConfigureAwait(false);
            Console.WriteLine($"TXT report : {Path.GetFullPath(options.OutputTxt)}");
        }

        if (options.OutputCsv is not null)
        {
            await reportService
                .ExportAsync(result, ExportFormat.Csv, options.OutputCsv, options.Delimiter)
                .ConfigureAwait(false);
            Console.WriteLine($"CSV report : {Path.GetFullPath(options.OutputCsv)}");
        }

        var statistics = result.Statistics;
        Console.WriteLine($"Document   : {loaded.DisplayName} ({loaded.Encoding})");
        Console.WriteLine($"Characters : {statistics.Characters.ToString("N0", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Words      : {statistics.Words.ToString("N0", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Lines      : {statistics.Lines.ToString("N0", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Paragraphs : {statistics.Paragraphs.ToString("N0", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Sentences  : {statistics.SentencesEstimate.ToString("N0", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Top words  : {result.TopWords.Count}");
        foreach (var word in result.TopWords.Take(5))
        {
            Console.WriteLine($"  {word.Rank,2}. {word.Word} — {word.Count} ({word.Percentage:F2} %)");
        }

        return ExitSuccess;
    }

    private sealed class AnalyzeArguments
    {
        public required string InputPath { get; init; }

        public required AnalysisOptions AnalysisOptions { get; init; }

        public string? OutputTxt { get; init; }

        public string? OutputCsv { get; init; }

        public CsvDelimiter Delimiter { get; init; } = CsvDelimiter.Comma;

        public TextEncodingChoice? Encoding { get; init; }
    }

    private static AnalyzeArguments? ParseAnalyzeArguments(string[] arguments, out string error)
    {
        error = string.Empty;
        if (arguments.Length < 2)
        {
            error = "--analyze requires an input file.";
            return null;
        }

        var input = arguments[1];
        if (!File.Exists(input))
        {
            error = $"Input file not found: {input}";
            return null;
        }

        var top = AnalysisRules.DefaultTopCount;
        var minimumFrequency = AnalysisRules.DefaultMinimumFrequency;
        var stopWordLanguage = StopWordLanguage.None;
        var excludeStopWords = false;
        var readingSpeed = AnalysisRules.DefaultReadingSpeed;
        string? outputTxt = null;
        string? outputCsv = null;
        var delimiter = CsvDelimiter.Comma;
        TextEncodingChoice? encoding = null;

        for (var index = 2; index < arguments.Length; index++)
        {
            string Next()
            {
                if (index + 1 >= arguments.Length)
                {
                    throw new FormatException($"Missing value after {arguments[index]}.");
                }

                return arguments[++index];
            }

            try
            {
                switch (arguments[index])
                {
                    case "--out-txt":
                        outputTxt = Next();
                        break;
                    case "--out-csv":
                        outputCsv = Next();
                        break;
                    case "--top":
                        top = int.Parse(Next(), CultureInfo.InvariantCulture);
                        break;
                    case "--min-freq":
                        minimumFrequency = int.Parse(Next(), CultureInfo.InvariantCulture);
                        break;
                    case "--stopwords":
                        stopWordLanguage = StopWordsFromCode(Next());
                        excludeStopWords = stopWordLanguage != StopWordLanguage.None;
                        break;
                    case "--reading-speed":
                        readingSpeed = int.Parse(Next(), CultureInfo.InvariantCulture);
                        break;
                    case "--delimiter":
                        delimiter = Next() == ";" ? CsvDelimiter.Semicolon : CsvDelimiter.Comma;
                        break;
                    case "--encoding":
                        encoding = Next().ToLowerInvariant() switch
                        {
                            "utf8" => TextEncodingChoice.Utf8WithReplacement,
                            "utf16le" => TextEncodingChoice.Utf16Le,
                            "utf16be" => TextEncodingChoice.Utf16Be,
                            "ansi" => TextEncodingChoice.Ansi,
                            _ => throw new FormatException("Unknown --encoding value.")
                        };
                        break;
                    default:
                        error = $"Unknown option: {arguments[index]}";
                        return null;
                }
            }
            catch (FormatException exception)
            {
                error = exception.Message;
                return null;
            }
        }

        return new AnalyzeArguments
        {
            InputPath = input,
            AnalysisOptions = new AnalysisOptions
            {
                TopCount = top,
                MinimumFrequency = minimumFrequency,
                ExcludeStopWords = excludeStopWords,
                StopWordLanguage = stopWordLanguage,
                ReadingSpeedWordsPerMinute = readingSpeed
            }.Clamp(),
            OutputTxt = outputTxt,
            OutputCsv = outputCsv,
            Delimiter = delimiter,
            Encoding = encoding
        };
    }

    private static StopWordLanguage StopWordsFromCode(string code) => code.ToLowerInvariant() switch
    {
        "none" => StopWordLanguage.None,
        "en" => StopWordLanguage.English,
        "uk" => StopWordLanguage.Ukrainian,
        "ru" => StopWordLanguage.Russian,
        "de" => StopWordLanguage.German,
        "fr" => StopWordLanguage.French,
        "es" => StopWordLanguage.Spanish,
        _ => throw new FormatException($"Unsupported stop word language: {code}")
    };

    private static void WriteHelp()
    {
        var builder = new StringBuilder();
        builder.AppendLine("TextScope 1.0.0 — text analyser");
        builder.AppendLine();
        builder.AppendLine("Usage:");
        builder.AppendLine("  TextScope.exe                                 start the graphical interface");
        builder.AppendLine("  TextScope.exe --selftest                      verify the native engine and runtime");
        builder.AppendLine("  TextScope.exe --analyze <file.txt> [options]  analyse a file without the UI");
        builder.AppendLine();
        builder.AppendLine("Options for --analyze:");
        builder.AppendLine("  --out-txt <path>       write the TXT report");
        builder.AppendLine("  --out-csv <path>       write the CSV report (UTF-8 with BOM)");
        builder.AppendLine("  --top <5..100>         number of top words (default 20)");
        builder.AppendLine("  --min-freq <n>         minimum word frequency (default 1)");
        builder.AppendLine("  --stopwords <code>     none|en|uk|ru|de|fr|es");
        builder.AppendLine("  --reading-speed <n>    words per minute (default 200)");
        builder.AppendLine("  --delimiter <,|;>      CSV delimiter (default ,)");
        builder.AppendLine("  --encoding <name>      utf8|utf16le|utf16be|ansi when detection is ambiguous");
        Console.Write(builder.ToString());
    }
}
