using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Pdf;

/// <summary>
/// What a document asks its font to write, and what of it the font can't write. A <see cref="PdfFontFace"/> notes it in
/// its <see cref="PdfFontFace.Coverage"/>, for a document that must not be written with a character replaced or left
/// out, such as the copy of a signed document.
/// </summary>
/// <remarks>
/// White space written as a plain space, and invisible characters left out, are no loss. Text that is written from right
/// to left, or whose letters change with the ones beside them, is never complete: the characters are in the font, but the
/// writer puts them one after another from left to right. A character outside the first plane of Unicode, such as an
/// emoji, can't be written with any font.
/// </remarks>
public sealed class PdfTextCoverage
{
    private const int MaxMissing = 20;

    // The right-to-left scripts, with their presentation forms; the byte order mark at the end of that block is not text.
    private static readonly (int From, int To)[] _rightToLeft =
    [
        (0x0590, 0x08FF), (0xFB1D, 0xFDFF), (0xFE70, 0xFEFC),
    ];

    // The scripts of South and South East Asia, Thai and Lao included, Tibetan and Mongolian, whose letters are reordered, stacked or joined.
    private static readonly (int From, int To)[] _shaped =
    [
        (0x0900, 0x109F), (0x1700, 0x18AF), (0x1900, 0x1AAF), (0x1B00, 0x1C4F), (0x1CD0, 0x1CFF), (0xA800, 0xA82F), (0xA840, 0xA95F), (0xA980, 0xAA7F), (0xAAE0, 0xAAFF), (0xABC0, 0xABFF),
    ];

    private readonly HashSet<char> _characters = [];
    private readonly List<string> _missing = [];

    /// <summary>
    /// Gets the visible characters of the document, each once.
    /// </summary>
    public IReadOnlyCollection<char> Characters => _characters;

    /// <summary>
    /// Gets the first characters that can't be written, each once and in the order the document has them. An accent
    /// written after its letter comes with the letter.
    /// </summary>
    public IReadOnlyList<string> Missing => _missing;

    /// <summary>
    /// Gets a value indicating whether the document has text that can't be written with any font: right-to-left text, text
    /// whose letters must be joined, stacked or reordered, or a character outside the first plane of Unicode.
    /// </summary>
    public bool HasUnsupportedText { get; private set; }

    /// <summary>
    /// Gets a value indicating whether everything was written as it is.
    /// </summary>
    public bool IsComplete => !HasUnsupportedText && _missing.Count == 0;

    /// <summary>
    /// Gets whether a character shows nothing, so leaving it out, or writing a space for it, loses nothing.
    /// </summary>
    internal static bool IsInvisible(char character)
        => char.IsWhiteSpace(character)
            || character is '\u034F' or (>= '\uFE00' and <= '\uFE0F')
            || (char.GetUnicodeCategory(character) == UnicodeCategory.Format && !TurnsRightToLeft(character));

    /// <summary>
    /// Notes the text to write, before its characters are looked up.
    /// </summary>
    /// <param name="text">The text, with its accents joined to their letters.</param>
    internal void Add(string text)
    {
        foreach (var character in text)
        {
            if (char.IsControl(character) || IsInvisible(character))
            {
                continue;
            }

            HasUnsupportedText |= char.IsSurrogate(character) || TurnsRightToLeft(character) || IsIn(_rightToLeft, character) || IsShaped(character);
            _characters.Add(character);
        }
    }

    /// <summary>
    /// Notes a character the font has no glyph for.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The position of the character.</param>
    internal void AddMissing(string text, int index)
    {
        var character = text[index];

        if (IsInvisible(character) || TurnsRightToLeft(character) || _missing.Count == MaxMissing)
        {
            return;
        }

        var start = index;

        while (start > 0 && char.GetUnicodeCategory(text[start]) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
        {
            start--;
        }

        var isPair = char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]);

        // Half of a pair is not text; it is named with the character that stands for one.
        var missing = char.IsSurrogate(character) && !isPair
            ? Rune.ReplacementChar.ToString()
            : text[start..(index + (isPair ? 2 : 1))];

        if (!_missing.Contains(missing, StringComparer.Ordinal))
        {
            _missing.Add(missing);
        }
    }

    // The marks that make the text after them run from right to left, or say that a letter does.
    private static bool TurnsRightToLeft(char character)
        => character is '\u061C' or '\u200F' or '\u202B' or '\u202E' or '\u2067';

    // A currency sign among them, such as the baht or the riel, stands alone beside an amount in any language.
    private static bool IsShaped(char character)
        => IsIn(_shaped, character) && char.GetUnicodeCategory(character) != UnicodeCategory.CurrencySymbol;

    private static bool IsIn((int From, int To)[] ranges, char character)
    {
        foreach (var (from, to) in ranges)
        {
            if (character >= from && character <= to)
            {
                return true;
            }
        }

        return false;
    }
}
