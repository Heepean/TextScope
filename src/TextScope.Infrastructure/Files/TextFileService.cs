using System.Text;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Infrastructure.Files;

/// <summary>
/// TXT reading and writing with explicit encoding handling.
/// <list type="bullet">
/// <item>BOM detection for UTF-8, UTF-16 LE and UTF-16 BE.</item>
/// <item>No BOM: strict UTF-8 is tried first; anything else requires an explicit choice from
/// the user instead of silently corrupting the text.</item>
/// <item>Saving is atomic and defaults to UTF-8 without BOM.</item>
/// </list>
/// </summary>
public sealed class TextFileService : ITextFileService
{
    private static readonly byte[] Utf8Bom = { 0xEF, 0xBB, 0xBF };
    private static readonly byte[] Utf16LeBom = { 0xFF, 0xFE };
    private static readonly byte[] Utf16BeBom = { 0xFE, 0xFF };

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    private static readonly UTF8Encoding RelaxedUtf8 = new(encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: false);

    private static readonly Encoding AnsiEncoding = CreateAnsiEncoding();

    private readonly IClock _clock;

    static TextFileService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public TextFileService(IClock clock)
    {
        _clock = clock;
    }

    public async Task<DocumentLoadResult> LoadAsync(string path, TextEncodingChoice? forcedEncoding = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        byte[] bytes;

        try
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists)
            {
                throw new TextScopeException(AppErrorCode.FileNotFound, "File does not exist.",
                    null, Path.GetFileName(fullPath));
            }

            if (info.Length > AnalysisRules.MaxInputBytes)
            {
                throw new TextScopeException(AppErrorCode.DocumentTooLarge,
                    $"File is {info.Length} bytes which exceeds the {AnalysisRules.MaxInputBytes} byte limit.",
                    null, AnalysisRules.MaxInputBytes / (1024 * 1024));
            }

            bytes = await ReadAllBytesAsync(fullPath, cancellationToken).ConfigureAwait(false);
        }
        catch (TextScopeException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw IoErrorMapper.Map(exception, AppErrorCode.LoadFailed, Path.GetFileName(fullPath));
        }

        var (text, encoding) = Decode(bytes, fullPath, forcedEncoding);

        return new DocumentLoadResult
        {
            Text = text,
            Encoding = encoding,
            ByteLength = bytes.LongLength,
            Path = fullPath,
            DisplayName = Path.GetFileName(fullPath),
            LoadedAt = _clock.UtcNow
        };
    }

    public async Task SaveAsync(string path, string text, TextEncodingKind encoding,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        text ??= string.Empty;
        try
        {
            var bytes = Encode(text, encoding);
            await AtomicFile.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw IoErrorMapper.Map(exception, AppErrorCode.SaveFailed, Path.GetFileName(path));
        }
    }

    public async Task<IReadOnlyList<EncodingFallback>> ProbeFallbacksAsync(string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] head;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
                8 * 1024, FileOptions.Asynchronous);
            var buffer = new byte[4096];
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            head = buffer.AsSpan(0, read).ToArray();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw IoErrorMapper.Map(exception, AppErrorCode.LoadFailed, Path.GetFileName(path));
        }

        var results = new List<EncodingFallback>(4);
        foreach (var choice in new[]
                 {
                     TextEncodingChoice.Utf8WithReplacement, TextEncodingChoice.Utf16Le,
                     TextEncodingChoice.Utf16Be, TextEncodingChoice.Ansi
                 })
        {
            results.Add(new EncodingFallback(choice, BuildSample(head, choice),
                "Encoding." + choice));
        }

        return results;
    }

    /// <summary>Encodes the text using the requested encoding (BOM included when applicable).</summary>
    public static byte[] Encode(string text, TextEncodingKind encoding)
    {
        return encoding switch
        {
            TextEncodingKind.Utf8Bom => WithPreamble(new UTF8Encoding(true), text),
            TextEncodingKind.Utf16Le => WithPreamble(new UnicodeEncoding(false, true, true), text),
            TextEncodingKind.Utf16Be => WithPreamble(new UnicodeEncoding(true, true, true), text),
            _ => new UTF8Encoding(false).GetBytes(text)
        };
    }

    private static byte[] WithPreamble(Encoding encoding, string text)
    {
        var preamble = encoding.GetPreamble();
        var body = encoding.GetBytes(text);
        if (preamble.Length == 0)
        {
            return body;
        }

        var result = new byte[preamble.Length + body.Length];
        preamble.CopyTo(result, 0);
        body.CopyTo(result, preamble.Length);
        return result;
    }

    private static (string Text, TextEncodingKind Encoding) Decode(byte[] bytes, string fullPath,
        TextEncodingChoice? forcedEncoding)
    {
        if (bytes.Length == 0)
        {
            return (string.Empty, TextEncodingKind.Utf8NoBom);
        }

        if (StartsWith(bytes, Utf8Bom))
        {
            return (StrictUtf8.GetString(bytes, Utf8Bom.Length, bytes.Length - Utf8Bom.Length),
                TextEncodingKind.Utf8Bom);
        }

        if (StartsWith(bytes, Utf16LeBom))
        {
            var decoder = new UnicodeEncoding(false, true, true);
            return (decoder.GetString(bytes, Utf16LeBom.Length, bytes.Length - Utf16LeBom.Length),
                TextEncodingKind.Utf16Le);
        }

        if (StartsWith(bytes, Utf16BeBom))
        {
            var decoder = new UnicodeEncoding(true, true, true);
            return (decoder.GetString(bytes, Utf16BeBom.Length, bytes.Length - Utf16BeBom.Length),
                TextEncodingKind.Utf16Be);
        }

        if (forcedEncoding is { } choice)
        {
            return DecodeWithChoice(bytes, choice);
        }

        /* No BOM: only a strict UTF-8 decode is safe to assume. */
        try
        {
            var decoded = StrictUtf8.GetString(bytes);
            if (LooksLikeBinaryOrUtf16(decoded))
            {
                throw new TextScopeException(AppErrorCode.EncodingUndetectable,
                    "The file has no BOM and decodes as UTF-8 into control characters, so the encoding is not reliable.",
                    null, Path.GetFileName(fullPath));
            }

            return (decoded, TextEncodingKind.Utf8NoBom);
        }
        catch (DecoderFallbackException)
        {
            throw new TextScopeException(AppErrorCode.EncodingUndetectable,
                "The file has no BOM and is not valid UTF-8.", null, Path.GetFileName(fullPath));
        }
    }

    private static (string Text, TextEncodingKind Encoding) DecodeWithChoice(byte[] bytes,
        TextEncodingChoice choice)
    {
        return choice switch
        {
            TextEncodingChoice.Utf16Le => (new UnicodeEncoding(false, false, false).GetString(bytes),
                TextEncodingKind.Utf16Le),
            TextEncodingChoice.Utf16Be => (new UnicodeEncoding(true, false, false).GetString(bytes),
                TextEncodingKind.Utf16Be),
            TextEncodingChoice.Ansi => (AnsiEncoding.GetString(bytes), TextEncodingKind.Utf8NoBom),
            _ => (RelaxedUtf8.GetString(bytes), TextEncodingKind.Utf8NoBom)
        };
    }

    /// <summary>
    /// Detects the common "this is not really UTF-8" cases: UTF-16 text without a BOM decodes
    /// into a stream of NUL characters, and binary data produces control characters.
    /// </summary>
    private static bool LooksLikeBinaryOrUtf16(string text)
    {
        var limit = Math.Min(text.Length, 4096);
        if (limit == 0)
        {
            return false;
        }

        var controls = 0;
        for (var i = 0; i < limit; i++)
        {
            var character = text[i];
            if (character == '\0')
            {
                return true;
            }

            if (character < 0x20 && character is not ('\t' or '\n' or '\r' or '\f' or '\v'))
            {
                controls++;
            }
        }

        return controls * 20 > limit;
    }

    private static bool StartsWith(byte[] bytes, byte[] prefix)
    {
        if (bytes.Length < prefix.Length)
        {
            return false;
        }

        for (var i = 0; i < prefix.Length; i++)
        {
            if (bytes[i] != prefix[i])
            {
                return false;
            }
        }

        return true;
    }

    private static string BuildSample(byte[] head, TextEncodingChoice choice)
    {
        try
        {
            var text = choice switch
            {
                TextEncodingChoice.Utf16Le => new UnicodeEncoding(false, false, false).GetString(head),
                TextEncodingChoice.Utf16Be => new UnicodeEncoding(true, false, false).GetString(head),
                TextEncodingChoice.Ansi => AnsiEncoding.GetString(head),
                _ => RelaxedUtf8.GetString(head)
            };
            text = text.Replace('\0', ' ').Replace("\r", " ", StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal);
            return text.Length <= 80 ? text : text[..80];
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    private static async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var memory = new MemoryStream((int)Math.Min(stream.Length, int.MaxValue));
        await stream.CopyToAsync(memory, 64 * 1024, cancellationToken).ConfigureAwait(false);
        return memory.ToArray();
    }

    private static Encoding CreateAnsiEncoding()
    {
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1251) ?? Encoding.Latin1;
        }
        catch (ArgumentException)
        {
            return Encoding.Latin1;
        }
        catch (NotSupportedException)
        {
            return Encoding.Latin1;
        }
    }
}
