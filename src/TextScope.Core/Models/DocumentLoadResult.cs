using TextScope.Core.Enums;

namespace TextScope.Core.Models;

/// <summary>Result of reading a TXT file, including the detected encoding.</summary>
public sealed record DocumentLoadResult
{
    public required string Text { get; init; }

    public required TextEncodingKind Encoding { get; init; }

    public required long ByteLength { get; init; }

    public string? Path { get; init; }

    public string? DisplayName { get; init; }

    public DateTimeOffset LoadedAt { get; init; }
}

/// <summary>One selectable fallback for files whose encoding cannot be detected reliably.</summary>
public sealed record EncodingFallback(TextEncodingChoice Choice, string Sample, string DisplayNameKey);
