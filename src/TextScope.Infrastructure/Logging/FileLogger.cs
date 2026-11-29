using System.Text;
using TextScope.Core.Abstractions;

namespace TextScope.Infrastructure.Logging;

/// <summary>
/// Minimal rotating diagnostic log. Never records document content: callers only pass short
/// messages and exceptions with file names, never text. The file is capped at 1 MiB and
/// rotated once (app.log.1), so the folder cannot grow without bound.
/// </summary>
public sealed class FileLogger : IAppLogger
{
    private const long MaxLogBytes = 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly AppDataPaths _paths;
    private readonly object _sync = new();

    public FileLogger(AppDataPaths paths)
    {
        _paths = paths;
        try
        {
            _paths.EnsureCreated();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            /* The log is best effort: a read only profile must not break the application. */
        }
    }

    public string LogFilePath => _paths.LogFile;

    public void LogInformation(string message) => Write("INFO", message, null);

    public void LogWarning(string message, Exception? exception = null) => Write("WARN", message, exception);

    public void LogError(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? exception)
    {
        try
        {
            var builder = new StringBuilder(256);
            builder.Append(DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",
                System.Globalization.CultureInfo.InvariantCulture));
            builder.Append(" [").Append(level).Append("] ").Append(Sanitize(message));
            if (exception is not null)
            {
                builder.Append(" | ").Append(exception.GetType().FullName).Append(": ")
                    .Append(Sanitize(exception.Message));
                if (!string.IsNullOrEmpty(exception.StackTrace))
                {
                    builder.Append(Environment.NewLine).Append(Sanitize(exception.StackTrace));
                }
            }

            var line = builder.ToString() + Environment.NewLine;
            lock (_sync)
            {
                RotateIfNeeded();
                File.AppendAllText(_paths.LogFile, line, Utf8);
            }
        }
        catch (Exception exception2) when (exception2 is IOException or UnauthorizedAccessException
                                               or ArgumentException or NotSupportedException)
        {
            /* Logging must never take the application down. */
        }
    }

    private void RotateIfNeeded()
    {
        var info = new FileInfo(_paths.LogFile);
        if (!info.Exists || info.Length < MaxLogBytes)
        {
            return;
        }

        var archive = _paths.LogFile + ".1";
        File.Move(_paths.LogFile, archive, overwrite: true);
    }

    /// <summary>Removes line breaks (log injection) and the user profile prefix (privacy).</summary>
    internal static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = value.Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
        {
            text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        return text.Length <= 4000 ? text : text[..4000];
    }
}

/// <summary>Testable clock.</summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
