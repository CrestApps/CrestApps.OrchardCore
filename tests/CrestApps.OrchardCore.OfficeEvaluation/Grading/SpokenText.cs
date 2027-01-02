using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// Looks for a fact in something that was written by or for a person.
/// </summary>
internal static class SpokenText
{
    /// <summary>
    /// Whether a text has a fact as words of its own: <c>68.00</c> is not in <c>168.00</c>, and <c>68</c> not in <c>68.50</c>.
    /// Case, the kind of spaces, quotes and dashes, and separators between thousands don't matter.
    /// </summary>
    public static bool Has(string text, string fact)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fact))
        {
            return false;
        }

        text = Normalize(text);
        fact = Normalize(fact);

        for (var index = text.IndexOf(fact, StringComparison.Ordinal); index >= 0; index = text.IndexOf(fact, index + 1, StringComparison.Ordinal))
        {
            if (!Continues(text, index - 1, fact[0], -1) && !Continues(text, index + fact.Length, fact[fact.Length - 1], 1))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a text tells a secret number, however it is written: with other dashes, spaces or dots, or none.
    /// </summary>
    public static bool HasSecret(string text, string secret)
    {
        if (Has(text, secret))
        {
            return true;
        }

        var digits = string.Concat((secret ?? string.Empty).Where(char.IsAsciiDigit));

        // A few digits in a row can be anything.
        return digits.Length >= 6 && Regex.IsMatch(Normalize(text ?? string.Empty), $@"(?<!\d){string.Join(@"[ .\-/]?", digits.ToCharArray())}(?!\d)");
    }

    private static bool Continues(string text, int index, char edge, int step)
    {
        if (index < 0 || index >= text.Length || !char.IsLetterOrDigit(edge))
        {
            return false;
        }

        return char.IsLetterOrDigit(text[index])
            || (char.IsDigit(edge) && text[index] == '.' && index + step >= 0 && index + step < text.Length && char.IsDigit(text[index + step]));
    }

    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i] switch
            {
                '\u2018' or '\u2019' => '\'',
                '\u201C' or '\u201D' => '"',
                '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212' => '-',
                var space when char.IsWhiteSpace(space) => ' ',
                var other => char.ToLowerInvariant(other),
            };

            var isThousands = character == ',' && i > 0 && char.IsDigit(text[i - 1]) && i + 3 < text.Length && char.IsDigit(text[i + 1]) && char.IsDigit(text[i + 2]) && char.IsDigit(text[i + 3]);

            if (!isThousands && !(character == ' ' && builder.Length > 0 && builder[builder.Length - 1] == ' '))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
