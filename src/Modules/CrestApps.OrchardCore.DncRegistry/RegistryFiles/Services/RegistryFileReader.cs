using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// Reads the files of the United States and Canadian registries: a number on each line, as ten digits or as its area
/// code, a comma and the rest. A file with changes adds a date and <c>A</c> for a number that came or <c>D</c> for one
/// that left.
/// </summary>
public static class RegistryFileReader
{
    private const int NumberLength = 10;
    private const int AreaCodeLength = 3;

    /// <summary>
    /// Reads one line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="kind">What the file holds.</param>
    /// <param name="record">The record, when the line is one.</param>
    /// <returns><see langword="true"/> when the line is a record.</returns>
    public static bool TryRead(string line, RegistryFileKind kind, out RegistryFileLine record)
    {
        record = default;

        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var fields = line.Split(',', StringSplitOptions.TrimEntries);
        var used = fields[0].Length == AreaCodeLength && fields.Length > 1 ? 2 : 1;
        var digits = used == 2 ? fields[0] + fields[1].Replace("-", string.Empty, StringComparison.Ordinal) : fields[0];

        // An area code and an exchange never begin with 0 or 1, so a number that lost a digit is noticed.
        if (digits.Length != NumberLength || !digits.All(char.IsAsciiDigit) || digits[0] < '2' || digits[AreaCodeLength] < '2')
        {
            return false;
        }

        var isRemoved = false;

        if (kind == RegistryFileKind.Changes)
        {
            var action = fields[^1];

            if (fields.Length <= used || (action is not "A" and not "D" and not "a" and not "d"))
            {
                return false;
            }

            isRemoved = action is "D" or "d";
        }

        record = new RegistryFileLine("+1" + digits, digits[..AreaCodeLength], isRemoved);

        return true;
    }

    /// <summary>
    /// Says whether the first line of a file is a line of titles.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> when it holds no digit at all.</returns>
    public static bool IsHeader(string line)
        => line is not null && line.Length > 0 && !line.Any(char.IsAsciiDigit);
}
