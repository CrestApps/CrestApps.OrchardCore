namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// Splits a person's full name for a file that takes its parts.
/// </summary>
internal static class PersonNames
{
    /// <summary>
    /// Splits a name: the first word, the last word and what is between.
    /// </summary>
    /// <param name="name">The full name.</param>
    /// <returns>The first, middle and last names; one word alone is the last name.</returns>
    public static (string First, string Middle, string Last) Split(string name)
    {
        var words = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return words.Length switch
        {
            0 => (null, null, null),
            1 => (null, null, words[0]),
            _ => (words[0], words.Length > 2 ? string.Join(' ', words[1..^1]) : null, words[^1]),
        };
    }
}
