namespace CrestApps.OrchardCore.Payroll.Core;

/// <summary>
/// Splits a person's full name for a file or a form that takes its parts.
/// </summary>
public static class PersonNames
{
    private static readonly HashSet<string> _suffixes = new(["Jr", "Sr", "II", "III", "IV", "2nd", "3rd", "4th"], StringComparer.OrdinalIgnoreCase);

    // They follow a name and are no part of it.
    private static readonly HashSet<string> _titles = new(["Esq", "PhD", "MD"], StringComparer.OrdinalIgnoreCase);

    // What a surname can start with, such as in de la Cruz, van den Berg or St. James.
    private static readonly HashSet<string> _particles = new(["af", "al", "bin", "da", "das", "de", "del", "della", "den", "der", "di", "dos", "du", "el", "ibn", "la", "las", "los", "st", "ten", "ter", "van", "vander", "von", "zu", "zur"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Splits a name: the first word, the surname (the last word with the particles before it, such as de la Cruz) and
    /// what is between. A suffix such as Jr. is none of them, and a title such as PhD is left out. "Van" alone with a
    /// capital is a middle name, as in Hung Van Nguyen: a surname such as van Dyke has it in lower case.
    /// </summary>
    /// <param name="name">The full name.</param>
    /// <returns>The first, middle and last names and the suffix, without its period; one word alone is the last name.</returns>
    public static (string First, string Middle, string Last, string Suffix) Split(string name)
    {
        var words = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        string suffix = null;

        // Someone needs two names besides a suffix: with fewer the word is a name.
        while (words.Count > 2 && words[^1].Replace(".", string.Empty, StringComparison.Ordinal).TrimEnd(',') is { } word && (_suffixes.Contains(word) || _titles.Contains(word)))
        {
            suffix = _suffixes.Contains(word) ? word : suffix;
            words.RemoveAt(words.Count - 1);
            words[^1] = words[^1].TrimEnd(',');
        }

        if (words.Count < 2)
        {
            return (null, null, words.Count == 0 ? null : words[0], suffix);
        }

        var last = words.Count - 1;

        while (last > 1 && _particles.Contains(words[last - 1].TrimEnd('.')))
        {
            last--;
        }

        if (last == words.Count - 2 && words[last] is "Van" or "VAN")
        {
            last++;
        }

        return (words[0], last > 1 ? string.Join(' ', words[1..last]) : null, string.Join(' ', words[last..]), suffix);
    }
}
