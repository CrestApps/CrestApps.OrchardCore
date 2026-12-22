using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Makes a value safe to put on one line of a text a payer signs.
/// </summary>
internal static class PlainText
{
    /// <summary>
    /// Puts a value on one line: line breaks and runs of spaces become one space, and characters that hide or turn around
    /// what follows are left out, so a name or a description can never look like another line of the terms.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value on one line, or <see langword="null"/> when nothing is left.</returns>
    public static string OneLine(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var line = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Control)
            {
                if (line.Length > 0 && line[^1] != ' ')
                {
                    line.Append(' ');
                }
            }
            else if (!TurnsAround(character))
            {
                line.Append(character);
            }
        }

        var result = line.ToString().Trim();

        return result.Length == 0 ? null : result;
    }

    // The marks that change the direction of the text after them.
    private static bool TurnsAround(char character)
        => character is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');
}
