using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore;

/// <summary>
/// Writes text in the plain letters a fixed format holds, such as a bank file.
/// </summary>
public static class AsciiText
{
    // The letters and marks Unicode does not split into a plain letter and an accent.
    private static readonly Dictionary<char, string> _replacements = new()
    {
        ['\u00c6'] = "AE",
        ['\u00e6'] = "ae",
        ['\u0152'] = "OE",
        ['\u0153'] = "oe",
        ['\u00d8'] = "O",
        ['\u00f8'] = "o",
        ['\u0141'] = "L",
        ['\u0142'] = "l",
        ['\u00df'] = "ss",
        ['\u1e9e'] = "SS",
        ['\u0110'] = "D",
        ['\u0111'] = "d",
        ['\u00d0'] = "D",
        ['\u00f0'] = "d",
        ['\u00de'] = "TH",
        ['\u00fe'] = "th",
        ['\u0126'] = "H",
        ['\u0127'] = "h",
        ['\u0131'] = "i",
        ['\u0166'] = "T",
        ['\u0167'] = "t",
        ['\u2018'] = "'",
        ['\u2019'] = "'",
        ['\u201c'] = "\"",
        ['\u201d'] = "\"",
        ['\u2013'] = "-",
        ['\u2014'] = "-",
        ['\u00a0'] = " ",
    };

    /// <summary>
    /// Replaces accented letters, ligatures and typographic marks by the nearest plain ones, such as <c>OE</c> for the
    /// ligature of <c>OEuvre</c>. Characters without a plain form, such as Greek letters, are left as they are, so the
    /// caller decides what becomes of them.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text with plain letters, or an empty string.</returns>
    public static string Fold(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);

        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (_replacements.TryGetValue(character, out var replacement))
            {
                builder.Append(replacement);
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
