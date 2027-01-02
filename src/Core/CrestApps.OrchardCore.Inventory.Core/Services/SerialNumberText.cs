namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Reads serial numbers typed one per line, or separated by commas or semicolons.
/// </summary>
public static class SerialNumberText
{
    /// <summary>
    /// The longest serial or lot number kept.
    /// </summary>
    public const int MaxLength = 100;

    private static readonly char[] _separators = ['\r', '\n', ',', ';'];

    /// <summary>
    /// Splits text into serial numbers, trimmed, without empty or repeated ones.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The serial numbers, in the order typed.</returns>
    public static IReadOnlyList<string> Split(string text)
        => string.IsNullOrWhiteSpace(text)
            ? []
            : [.. text.Split(_separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(serial => serial.Length is > 0 and <= MaxLength)
                .Distinct(StringComparer.OrdinalIgnoreCase)];
}
