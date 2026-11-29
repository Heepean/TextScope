using System.Globalization;
using System.Text;
using System.Text.Json;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Core;

namespace TextScope.Infrastructure.Files;

/// <summary>
/// Atomic file writes. The payload is written to a temporary file in the target directory and
/// only then moved over the destination, so a crash or a full disk can never destroy the
/// previous version of a user file or a JSON store.
/// </summary>
public static class AtomicFile
{
    public static async Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(bytes);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                             FileShare.None, 64 * 1024, FileOptions.Asynchronous))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    public static Task WriteAllTextAsync(string path, string text, Encoding encoding,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        /* GetBytes() never emits the preamble, so a UTF-8-with-BOM writer needs it prepended. */
        var preamble = encoding.GetPreamble();
        var body = encoding.GetBytes(text ?? string.Empty);
        if (preamble.Length == 0)
        {
            return WriteAllBytesAsync(path, body, cancellationToken);
        }

        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);
        return WriteAllBytesAsync(path, bytes, cancellationToken);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            /* Best effort cleanup of the temporary file. */
        }
        catch (UnauthorizedAccessException)
        {
            /* Best effort cleanup of the temporary file. */
        }
    }
}

/// <summary>Shared JSON options for every local store (UTF-8, indented, camelCase).</summary>
public static class JsonStoreOptions
{
    public static JsonSerializerOptions Create()
    {
        return new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never
        };
    }
}

/// <summary>Moves an unreadable JSON store to the backups folder and returns the backup path.</summary>
public static class CorruptedFileBackup
{
    public static string? TryBackup(string filePath, string backupsDirectory, string prefix)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            Directory.CreateDirectory(backupsDirectory);
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var target = Path.Combine(backupsDirectory, $"{prefix}-{stamp}-{Guid.NewGuid():N}.json");
            File.Move(filePath, target, overwrite: true);
            return target;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>Maps file system exceptions to the application error codes.</summary>
public static class IoErrorMapper
{
    public static TextScopeException Map(Exception exception, AppErrorCode fallback, string targetName,
        string? technicalMessage = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var code = exception switch
        {
            FileNotFoundException => AppErrorCode.FileNotFound,
            DirectoryNotFoundException => AppErrorCode.FileNotFound,
            UnauthorizedAccessException => AppErrorCode.AccessDenied,
            IOException io when IsSharingViolation(io) => AppErrorCode.FileInUse,
            OutOfMemoryException => AppErrorCode.OutOfMemory,
            _ => fallback
        };

        return new TextScopeException(code,
            technicalMessage ?? $"{exception.GetType().Name}: {exception.Message}", exception, targetName);
    }

    public static bool IsSharingViolation(IOException exception)
    {
        var win32 = exception.HResult & 0xFFFF;
        return win32 is 32 or 33; /* ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION */
    }
}
