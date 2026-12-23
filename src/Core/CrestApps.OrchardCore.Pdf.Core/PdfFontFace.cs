using System.Globalization;
using System.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Fonts.TrueType;
using UglyToad.PdfPig.Fonts.TrueType.Parser;
using UglyToad.PdfPig.Writer;

namespace CrestApps.OrchardCore.Pdf;

/// <summary>
/// One face of the font of a PDF document, measured and written with PdfPig: an installed TrueType font, embedded as a
/// subset of the characters the document uses, or Helvetica, one of the fonts every PDF reader has, when the host has
/// no usable font.
/// </summary>
/// <remarks>
/// A character the font has no glyph for is written as a question mark, except an invisible character or a separate
/// accent, which is left out; Helvetica writes the letters of ASCII, so an accented letter is written without its
/// accent. A PdfPig TrueType font holds up to 255 different characters, so the font is embedded again for the next
/// 255.
/// </remarks>
public sealed class PdfFontFace
{
    private const int CharactersPerFont = 255;

    // Helvetica and the fonts that stand in for Arial have about the same vertical metrics.
    private const double StandardAscent = 0.905;
    private const double StandardLineHeight = 1.15;

    // The characters every font must have, so any text can be written with it once its other characters are replaced.
    private const string RequiredCharacters = " ?.,-0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private readonly PdfDocumentBuilder _builder;
    private readonly byte[] _file;
    private readonly TrueTypeFont _trueType;
    private readonly double _unitsPerEm;
    private readonly Standard14Font _standardFont;
    private readonly Dictionary<char, double> _standardWidths;
    private readonly Dictionary<char, double> _widths = [];
    private readonly List<EmbeddedFont> _embedded = [];

    private PdfFontFace(
        PdfDocumentBuilder builder,
        byte[] file,
        TrueTypeFont trueType,
        bool simulatesBold)
    {
        _builder = builder;
        _file = file;
        _trueType = trueType;
        _unitsPerEm = trueType.GetUnitsPerEm();
        SimulatesBold = simulatesBold;

        var header = trueType.TableRegister.HorizontalHeaderTable;
        Ascent = header.Ascent / _unitsPerEm;
        LineHeight = (header.Ascent - header.Descent + header.LineGap) / _unitsPerEm;

        if (Ascent <= 0 || LineHeight < Ascent || LineHeight > 2)
        {
            Ascent = StandardAscent;
            LineHeight = StandardLineHeight;
        }
    }

    private PdfFontFace(
        PdfDocumentBuilder builder,
        Standard14Font standardFont)
    {
        _builder = builder;
        _standardFont = standardFont;
        _standardWidths = [];
        Ascent = StandardAscent;
        LineHeight = StandardLineHeight;

        var metrics = Standard14.GetAdobeFontMetrics(standardFont);

        // PdfPig writes Helvetica in the standard encoding, where the quote and the backtick have other codes.
        for (var character = ' '; character <= '~'; character++)
        {
            var code = character switch
            {
                '\'' => 169,
                '`' => 193,
                _ => character,
            };

            var metric = metrics.CharacterMetrics.Values.FirstOrDefault(value => value.CharacterCode == code);

            if (metric is not null)
            {
                _standardWidths[character] = metric.Width.X / 1000;
            }
        }
    }

    /// <summary>
    /// Gets the distance from the top of a line to its baseline, as a fraction of the font size.
    /// </summary>
    public double Ascent { get; }

    /// <summary>
    /// Gets the height of a line, as a fraction of the font size.
    /// </summary>
    public double LineHeight { get; }

    /// <summary>
    /// Gets a value indicating whether the face is bold by outlining the regular face, because the font has no bold
    /// face.
    /// </summary>
    public bool SimulatesBold { get; }

    /// <summary>
    /// Gets or sets where <see cref="Prepare"/> notes the text it is given and the characters the font can't write, for a
    /// document that must not lose any; <see langword="null"/>, the default, when no one asks.
    /// </summary>
    public PdfTextCoverage Coverage { get; set; }

    /// <summary>
    /// Creates a face from a TrueType font file.
    /// </summary>
    /// <param name="builder">The document the face writes in.</param>
    /// <param name="file">The TrueType file.</param>
    /// <param name="simulatesBold">Whether to write the face bold by outlining it.</param>
    /// <returns>
    /// The face, or <see langword="null"/> when the font cannot be read; <see cref="CanUse"/> checks that PdfPig can
    /// write with it.
    /// </returns>
    public static PdfFontFace FromTrueType(PdfDocumentBuilder builder, byte[] file, bool simulatesBold)
    {
        var trueType = Parse(file);

        return trueType is null
            ? null
            : new PdfFontFace(builder, file, trueType, simulatesBold);
    }

    /// <summary>
    /// Creates a face from one of the fonts every PDF reader has.
    /// </summary>
    /// <param name="builder">The document the face writes in.</param>
    /// <param name="font">The font.</param>
    /// <returns>The face.</returns>
    public static PdfFontFace FromStandard(PdfDocumentBuilder builder, Standard14Font font)
    {
        return new PdfFontFace(builder, font);
    }

    /// <summary>
    /// Checks that PdfPig can write with a TrueType font file, and that the font has the characters of plain text.
    /// </summary>
    /// <param name="file">The TrueType file.</param>
    /// <returns><see langword="true"/> when the font can be used.</returns>
    public static bool CanUse(byte[] file)
    {
        return CanEmbed(file, RequiredCharacters, requireText: true);
    }

    /// <summary>
    /// Creates a face from a TrueType font file that holds symbols or digits and not the letters of plain text, such
    /// as the font of the line at the bottom of a check. Write only the characters <see cref="Supports"/> accepts.
    /// </summary>
    /// <param name="builder">The document the face writes in.</param>
    /// <param name="file">The TrueType file.</param>
    /// <returns>The face, or <see langword="null"/> when the font cannot be read.</returns>
    public static PdfFontFace FromSymbolFont(PdfDocumentBuilder builder, byte[] file)
    {
        var trueType = Parse(file, requireText: false);

        return trueType is null
            ? null
            : new PdfFontFace(builder, file, trueType, simulatesBold: false);
    }

    /// <summary>
    /// Checks that PdfPig can write the given characters with a TrueType font file that holds symbols or digits.
    /// </summary>
    /// <param name="file">The TrueType file.</param>
    /// <param name="characters">The characters the font must write.</param>
    /// <returns><see langword="true"/> when the font has the characters and can be embedded.</returns>
    public static bool CanUseSymbols(byte[] file, string characters)
    {
        ArgumentException.ThrowIfNullOrEmpty(characters);

        return CanEmbed(file, characters, requireText: false);
    }

    /// <summary>
    /// Gets whether a TrueType font file has the characters of plain text and all of the given ones.
    /// </summary>
    /// <param name="file">The TrueType file.</param>
    /// <param name="characters">The characters.</param>
    /// <returns><see langword="true"/> when it has them; <see cref="CanUse"/> checks that PdfPig can write with it.</returns>
    internal static bool Has(byte[] file, string characters)
    {
        return Parse(file) is { } font && characters.All(character => GetTrueTypeWidth(font, character) is not null);
    }

    private static bool CanEmbed(byte[] file, string characters, bool requireText)
    {
        var parsed = Parse(file, requireText);

        if (parsed is null || !characters.All(character => GetTrueTypeWidth(parsed, character) is not null))
        {
            return false;
        }

        // Only writing a document with the font checks everything PdfPig needs to embed it, such as TrueType
        // outlines rather than PostScript ones, and a PostScript name.
        try
        {
            using var builder = new PdfDocumentBuilder();
            var font = builder.AddTrueTypeFont(file);

            builder.AddPage(PageSize.Letter).AddText(characters, 10, new PdfPoint(0, 0), font);
            builder.Build();

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Prepares a value to be measured and written: line breaks are kept as <c>\n</c>, other control characters
    /// become spaces, an accent written after its letter is joined to it, and characters the font has no glyph for
    /// are replaced, or left out when they are invisible or separate accents.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text the font can write.</returns>
    public string Prepare(string value)
        => PrepareCore(value, Coverage);

    /// <summary>
    /// Gets whether the font writes a value as it is: every character has a glyph, and none of it runs from right to left
    /// or needs its letters joined, which the writer doesn't do.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when <see cref="Prepare"/> loses nothing of it.</returns>
    public bool CanWrite(string value)
    {
        var coverage = new PdfTextCoverage();

        PrepareCore(value, coverage);

        return coverage.IsComplete;
    }

    private string PrepareCore(string value, PdfTextCoverage coverage)
    {
        var text = PdfText.Clean(value);

        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        text = Compose(text);
        coverage?.Add(text);

        StringBuilder builder = null;

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];

            if (character == '\n' || GetWidth(character) is not null)
            {
                builder?.Append(character);

                continue;
            }

            builder ??= new StringBuilder(text.Length).Append(text, 0, index);
            coverage?.AddMissing(text, index);

            // A question mark would show an invisible character, such as a byte order mark, or an accent the font
            // cannot write.
            if (char.GetUnicodeCategory(character) is UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            // A character outside the first plane is a pair of chars, and is replaced once.
            if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                index++;
            }

            builder.Append(Substitute(character));
        }

        return builder?.ToString() ?? text;
    }

    /// <summary>
    /// Gets whether the font has a glyph for a character.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> when the font can write the character.</returns>
    public bool Supports(char character)
    {
        return GetWidth(character) is not null;
    }

    /// <summary>
    /// Measures a line of prepared text.
    /// </summary>
    /// <param name="text">The text, from <see cref="Prepare"/>.</param>
    /// <param name="size">The font size, in points.</param>
    /// <returns>The width, in points.</returns>
    public double Measure(string text, double size)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var width = 0d;

        foreach (var character in text)
        {
            width += GetWidth(character) ?? 0;
        }

        return width * size;
    }

    /// <summary>
    /// Measures a prepared character.
    /// </summary>
    /// <param name="character">The character, from text <see cref="Prepare"/> returned.</param>
    /// <param name="size">The font size, in points.</param>
    /// <returns>The width, in points.</returns>
    public double Measure(char character, double size)
    {
        return (GetWidth(character) ?? 0) * size;
    }

    /// <summary>
    /// Writes a line of prepared text, in the colors and the text rendering mode the page is set to.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="text">The text, from <see cref="Prepare"/>, without line breaks.</param>
    /// <param name="size">The font size, in points.</param>
    /// <param name="x">The left of the text, in points from the left of the page.</param>
    /// <param name="baseline">The baseline of the text, in points from the bottom of the page.</param>
    public void Write(PdfPageBuilder page, string text, double size, double x, double baseline)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var start = 0;

        while (start < text.Length)
        {
            var (font, length) = TakeRun(text, start);
            var run = text.Substring(start, length);

            page.AddText(run, size, new PdfPoint(x, baseline), font);
            x += Measure(run, size);
            start += length;
        }
    }

    private (PdfDocumentBuilder.AddedFont Font, int Length) TakeRun(string text, int start)
    {
        if (_file is null)
        {
            if (_embedded.Count == 0)
            {
                _embedded.Add(new EmbeddedFont(_builder.AddStandard14Font(_standardFont)));
            }

            return (_embedded[0].Font, text.Length - start);
        }

        var embedded = _embedded.FirstOrDefault(font => font.Characters.Contains(text[start]))
            ?? _embedded.FirstOrDefault(font => font.Characters.Count < CharactersPerFont);

        if (embedded is null)
        {
            // Fonts are embedded when they write their first character: a font that writes nothing is not embedded.
            embedded = new EmbeddedFont(_builder.AddTrueTypeFont(_file));
            _embedded.Add(embedded);
        }

        var length = 0;

        while (start + length < text.Length)
        {
            var character = text[start + length];

            if (!embedded.Characters.Contains(character))
            {
                if (embedded.Characters.Count >= CharactersPerFont)
                {
                    break;
                }

                embedded.Characters.Add(character);
            }

            length++;
        }

        return (embedded.Font, length);
    }

    private char Substitute(char character)
    {
        if (char.IsWhiteSpace(character))
        {
            return ' ';
        }

        if (char.IsSurrogate(character))
        {
            return '?';
        }

        // An accented letter is written without its accent when the font has the letter, as Helvetica has.
        var decomposed = character.ToString().Normalize(NormalizationForm.FormD);

        if (decomposed.Length > 1 && GetWidth(decomposed[0]) is not null)
        {
            return decomposed[0];
        }

        return '?';
    }

    private static string Compose(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            // Text with half of a surrogate pair cannot be normalized; its accents stay apart from their letters.
            return text;
        }
    }

    private double? GetWidth(char character)
    {
        if (_standardWidths is not null)
        {
            return _standardWidths.TryGetValue(character, out var standardWidth)
                ? standardWidth
                : null;
        }

        if (!_widths.TryGetValue(character, out var width))
        {
            width = GetTrueTypeWidth(_trueType, character) is { } units ? units / _unitsPerEm : double.NaN;
            _widths[character] = width;
        }

        return double.IsNaN(width) ? null : width;
    }

    private static double? GetTrueTypeWidth(TrueTypeFont font, char character)
    {
        if (char.IsSurrogate(character))
        {
            return null;
        }

        try
        {
            var glyph = font.WindowsUnicodeCMap.CharacterCodeToGlyphIndex(character);

            // PdfPig embeds the glyph and the width the Windows Unicode table maps a character to, but writes the
            // character only when the glyph of the first table that maps it has a box. A character the font maps to
            // no glyph would be written as an empty box.
            if (glyph == 0 ||
                !font.TryGetBoundingBox(character, _ => glyph, out _) ||
                !font.TryGetBoundingBox(character, out _))
            {
                return null;
            }

            return font.TableRegister.HorizontalMetricsTable.GetAdvanceWidth(glyph);
        }
        catch (Exception)
        {
            // A glyph PdfPig cannot read is treated as missing, and replaced like one.
            return null;
        }
    }

    private static TrueTypeFont Parse(byte[] file, bool requireText = true)
    {
        if (file is not { Length: > 0 })
        {
            return null;
        }

        try
        {
            var font = TrueTypeFontParser.Parse(new TrueTypeDataBytes(file));
            var tables = font.TableRegister;

            // The tables the font is measured with, and those PdfPig reads first to embed it; CanUse embeds the font
            // to check the rest.
            if (tables.CMapTable is null ||
                tables.Os2Table is null ||
                tables.PostScriptTable is null ||
                tables.NameTable is null ||
                tables.HorizontalHeaderTable is null ||
                tables.HorizontalMetricsTable is null ||
                font.WindowsUnicodeCMap is null ||
                font.GetUnitsPerEm() <= 0)
            {
                return null;
            }

            return !requireText || RequiredCharacters.All(character => GetTrueTypeWidth(font, character) is not null)
                ? font
                : null;
        }
        catch (Exception)
        {
            // A font PdfPig cannot read is not used; another font, or Helvetica, writes the document.
            return null;
        }
    }

    private sealed class EmbeddedFont
    {
        public EmbeddedFont(PdfDocumentBuilder.AddedFont font)
        {
            Font = font;
        }

        public PdfDocumentBuilder.AddedFont Font { get; }

        public HashSet<char> Characters { get; } = [];
    }
}
