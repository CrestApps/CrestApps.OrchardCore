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

    private static bool IsAllowed(Rune rune)
        => Rune.GetUnicodeCategory(rune) switch
        {
            // Both are typed for an apostrophe, as in O´Brien.
            UnicodeCategory.ModifierSymbol => rune.Value is '`' or '´',

            // Joins letters, or keeps them apart, in Persian and the scripts of India. The other format characters show
            // nothing or turn the direction of the text.
            UnicodeCategory.Format => rune.Value is 0x200C or 0x200D,

            // A keycap or a circle around a character.
            UnicodeCategory.EnclosingMark => false,
            UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.OtherSymbol => false,
            UnicodeCategory.Control or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned => false,
            UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => false,
            _ => true,
        };
}
