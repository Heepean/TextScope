using TextScope.Core.Enums;

namespace TextScope.Core.Models;

/// <summary>
/// Single exception type used across the application. Carries a stable error code (used to
/// pick a localised message), an optional technical detail (written to the log only) and
/// optional format arguments for the message template.
/// </summary>
public class TextScopeException : Exception
{
    public TextScopeException(AppErrorCode code, string technicalMessage, Exception? innerException = null,
        params object[] messageArguments)
        : base(technicalMessage, innerException)
    {
        Code = code;
        MessageArguments = messageArguments;
    }

    public AppErrorCode Code { get; }

    public IReadOnlyList<object> MessageArguments { get; }
}
