using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Says what may be in the name of a person who signs: the letters, accents and digits of every script, spaces and
/// punctuation such as an apostrophe or a hyphen. An emoji or another symbol is no part of a name, and the signed copy,
/// which prints the name, could never be written with it.
/// </summary>
internal static class SignerNames
{
    private const int ZeroWidthNonJoiner = 0x200C;
    private const int ZeroWidthJoiner = 0x200D;

    /// <summary>
    /// Gets a name as it is kept: with one space between its words, and without the invisible characters that come along
    /// when it is pasted, such as a direction mark or a soft hyphen, which its owner couldn't find to remove. The two that
    /// join letters or keep them apart stay between letters, where Persian and the scripts of India need them.
    /// </summary>
    /// <param name="name">The name as it was entered.</param>
    /// <returns>The name, or <see langword="null"/> when nothing of it can be seen.</returns>
    public static string Clean(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        Rune[] runes = [.. name.EnumerateRunes()];
        var builder = new StringBuilder(name.Length);

        for (var index = 0; index < runes.Length; index++)
        {
            if (Rune.GetUnicodeCategory(runes[index]) != UnicodeCategory.Format
                || (runes[index].Value is ZeroWidthNonJoiner or ZeroWidthJoiner && index > 0 && index < runes.Length - 1 && IsLetter(runes[index - 1]) && IsLetter(runes[index + 1])))
            {
                builder.Append(runes[index].ToString());
            }
        }

        var cleaned = string.Join(' ', builder.ToString().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>
    /// Gets whether a name has only characters of a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it does, or when it is empty.</returns>
    public static bool IsValid(string name)
    {
        foreach (var rune in (name ?? string.Empty).EnumerateRunes())
        {
            // Half of a surrogate pair reads as the replacement character, which is a symbol.
            if (!IsAllowed(rune))
            {
                return false;
            }
        }

        return true;
    }

    // A vowel sign or an accent belongs to its letter.
    private static bool IsLetter(Rune rune)
        => Rune.IsLetter(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static bool IsAllowed(Rune rune)
        => Rune.GetUnicodeCategory(rune) switch
        {
            // Both are typed for an apostrophe, as in O´Brien.
            UnicodeCategory.ModifierSymbol => rune.Value is '`' or '´',

            // Joins letters, or keeps them apart, in Persian and the scripts of India. The other format characters show
            // nothing or turn the direction of the text.
            UnicodeCategory.Format => rune.Value is ZeroWidthNonJoiner or ZeroWidthJoiner,

            // A keycap or a circle around a character.
            UnicodeCategory.EnclosingMark => false,
            UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.OtherSymbol => false,
            UnicodeCategory.Control or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned => false,
            UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => false,
            _ => true,
        };
}
