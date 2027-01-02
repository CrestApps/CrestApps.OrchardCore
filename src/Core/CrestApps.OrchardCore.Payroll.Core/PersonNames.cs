using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Payroll.Core;

/// <summary>
/// Splits a person's full name for a file or a form that takes its parts.
/// </summary>
public static class PersonNames
{
    // The files take letters alone, so a number is written as a numeral.
    private static readonly Dictionary<string, string> _suffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Jr"] = "Jr",
        ["Sr"] = "Sr",
        ["II"] = "II",
        ["III"] = "III",
        ["IV"] = "IV",
        ["2nd"] = "II",
        ["3rd"] = "III",
        ["4th"] = "IV",
    };

    // They follow a name and are no part of it.
    private static readonly HashSet<string> _titles = new(["Esq", "PhD", "MD"], StringComparer.OrdinalIgnoreCase);

    // Before one of these family names, Van is the common Vietnamese middle name and no part of the surname.
    private static readonly HashSet<string> _vietnamese = new(["Bach", "Bui", "Cao", "Chau", "Chu", "Dang", "Dao", "Diep", "Dinh", "Do", "Doan", "Dong", "Duong", "Giang", "Ha", "Ho", "Hoang", "Hua", "Huynh", "Khuu", "Kieu", "La", "Lai", "Lam", "Le", "Lieu", "Luong", "Luu", "Ly", "Mac", "Mai", "Nghiem", "Ngo", "Nguyen", "Pham", "Phan", "Phung", "Quach", "Quan", "Ta", "Tang", "Thach", "Thai", "To", "Tong", "Tran", "Trieu", "Trinh", "Truong", "Vo", "Vu", "Vuong"], StringComparer.OrdinalIgnoreCase);

    // What a surname can start with, such as in de la Cruz, van den Berg or St. James.
    private static readonly HashSet<string> _particles = new(["af", "al", "bin", "da", "das", "de", "del", "della", "den", "der", "di", "dos", "du", "el", "ibn", "la", "las", "los", "st", "ten", "ter", "van", "vander", "von", "zu", "zur"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Splits a name: the first word, the surname (the last word with the particles before it, such as de la Cruz) and
    /// what is between. A suffix such as Jr. is none of them, and a title such as PhD is left out. Van is a
    /// middle name before a Vietnamese family name, as in Hung Van Nguyen, and part of the surname before another one.
    /// </summary>
    /// <param name="name">The full name.</param>
    /// <returns>The first, middle and last names and the suffix, without its period; one word alone is the last name.</returns>
    public static (string First, string Middle, string Last, string Suffix) Split(string name)
    {
        var words = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        string suffix = null;

        // Someone needs two names besides a suffix: with fewer the word is a name.
        while (words.Count > 2 && words[^1].Replace(".", string.Empty, StringComparison.Ordinal).TrimEnd(',') is { } word && (_suffixes.ContainsKey(word) || _titles.Contains(word)))
        {
            suffix = _suffixes.GetValueOrDefault(word, suffix);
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

        if (last == words.Count - 2 && string.Equals(words[last], "van", StringComparison.OrdinalIgnoreCase) && _vietnamese.Contains(Plain(words[^1])))
        {
            last++;
        }

        return (words[0], last > 1 ? string.Join(' ', words[1..last]) : null, string.Join(' ', words[last..]), suffix);
    }

    // The letters without their marks.
    private static string Plain(string word)
        => new([.. word.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .Select(character => character switch
            {
                '\u0111' => 'd',
                '\u0110' => 'D',
                _ => character,
            })]);
}
