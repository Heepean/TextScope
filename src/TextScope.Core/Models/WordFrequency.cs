namespace TextScope.Core.Models;

/// <summary>
/// One row of the frequency table. <see cref="Word"/> is the display form (first surface
/// spelling seen for the key), <see cref="NormalizedWord"/> is the case folded, NFC
/// normalised key used for grouping.
/// </summary>
public sealed record WordFrequency
{
    public required string Word { get; init; }

    public required string NormalizedWord { get; init; }

    public required long Count { get; init; }

    public required double Percentage { get; init; }

    public required int Rank { get; init; }
}
