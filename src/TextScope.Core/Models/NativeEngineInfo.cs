namespace TextScope.Core.Models;

public sealed record NativeEngineInfo
{
    public required string Name { get; init; }

    public required string Version { get; init; }

    public required int ApiVersion { get; init; }

    public required string UnicodeLibrary { get; init; }

    public string UnicodeVersion { get; init; } = string.Empty;

    public static NativeEngineInfo Unknown { get; } = new()
    {
        Name = "TextScope.Native",
        Version = "unknown",
        ApiVersion = 0,
        UnicodeLibrary = "unknown"
    };
}
