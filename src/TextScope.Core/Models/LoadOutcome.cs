namespace TextScope.Core.Models;

/// <summary>
/// Wraps a value loaded from disk together with the recovery information the UI needs.
/// </summary>
public sealed record LoadOutcome<T>
{
    public required T Value { get; init; }

    /// <summary>True when the file was unreadable and defaults were restored.</summary>
    public bool RecoveredFromCorruption { get; init; }

    /// <summary>Path of the backup that was made before restoring defaults.</summary>
    public string? BackupPath { get; init; }

    /// <summary>True when the file did not exist and defaults were used silently.</summary>
    public bool CreatedDefaults { get; init; }
}
