using CrestApps.OrchardCore.Pdf;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CrestApps.OrchardCore.Tests.Core.Pdf;

public sealed class PdfFontFaceTests
{
    // Georgia maps its characters for Mac Roman before Unicode, so its accented letters are other glyphs there.
    private static readonly string _georgiaPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "georgia.ttf");

    public static bool IsGeorgiaInstalled => File.Exists(_georgiaPath);

    public static bool IsArialUsable => PdfFontSet.GetInstalled("Arial").Regular is not null;

    [Theory]
    [InlineData("Pay $5,000 (\"net 30\").", true)]
    [InlineData("\uFEFFPay\u00A0now\u2003please\u200B", true)]
    [InlineData("Pay \u00A35,000", false)]
    [InlineData("Jos\u00E9", false)]
    [InlineData("Jose\u0301", false)]
    [InlineData("\u201CQuoted\u201D", false)]
    [InlineData("\u05E9\u05DC\u05D5\u05DD", false)]
    [InlineData("\U0001F600", false)]
    public void CanWrite_WhenTheFontIsHelvetica_ShouldBeFalseForWhateverItWouldLose(string text, bool expected)
    {
        // Arrange
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontFace.FromStandard(builder, Standard14Font.Helvetica);

        // Act
        var canWrite = font.CanWrite(text);

        // Assert
        Assert.Equal(expected, canWrite);
    }

    // Arial has these characters, but the writer neither turns nor joins them.
    [Theory(Skip = "No TrueType font is installed.", SkipUnless = nameof(IsArialUsable))]
    [InlineData("Jos\u00E9 pays \u00A35,000 \u2013 \u201Cnet\u201D", true)]
    [InlineData("\u05E9\u05DC\u05D5\u05DD", false)]
    [InlineData("\u0645\u0631\u062D\u0628\u0627", false)]
    [InlineData("Pay \u202E005$", false)]
    [InlineData("\u0928\u092E\u0938\u094D\u0924\u0947", false)]
    [InlineData("\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35", false)]
    [InlineData("\u0EAA\u0EB0\u0E9A\u0EB2\u0E8D", false)]
    [InlineData("\U0001F600", false)]
    public void CanWrite_WhenTheTextRunsFromRightToLeftOrMustBeShaped_ShouldBeFalse(string text, bool expected)
    {
        // Arrange
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontSet.GetInstalled("Arial").CreateRegular(builder);

        // Act
        var canWrite = font.CanWrite(text);

        // Assert
        Assert.Equal(expected, canWrite);
    }

    [Theory]
    [InlineData("\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35")]
    [InlineData("\u0EAA\u0EB0\u0E9A\u0EB2\u0E8D")]
    [InlineData("\u1797\u17B6\u179F\u17B6")]
    public void Coverage_ShouldSayThatNoFontHelps_WhenLettersAreStacked(string text)
    {
        // Arrange: Thai, Lao and Khmer.
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontFace.FromStandard(builder, Standard14Font.Helvetica);
        font.Coverage = new PdfTextCoverage();

        // Act
        font.Prepare(text);

        // Assert
        Assert.True(font.Coverage.HasUnsupportedText);
    }

    [Theory]
    [InlineData("\u0E3F")]
    [InlineData("\u17DB")]
    [InlineData("\u09F3")]
    [InlineData("\u0BF9")]
    public void Coverage_ShouldAskForAFont_WhenACurrencySignIsMissing(string sign)
    {
        // Arrange: the baht, the riel, the taka and the Tamil rupee beside an amount in English.
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontFace.FromStandard(builder, Standard14Font.Helvetica);
        font.Coverage = new PdfTextCoverage();

        // Act
        font.Prepare($"Pay {sign}500");

        // Assert
        Assert.False(font.Coverage.HasUnsupportedText);
        Assert.Equal([sign], font.Coverage.Missing);
    }

    [Fact]
    public void Coverage_ShouldNameEachMissingCharacterOnce_WithTheLetterOfAnAccent()
    {
        // Arrange
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontFace.FromStandard(builder, Standard14Font.Helvetica);
        font.Coverage = new PdfTextCoverage();

        // Act: a letter with a composed accent, twice, one no composed letter exists for, and a pound sign.
        font.Prepare("Caf\u00E9 caf\u00E9");
        font.Prepare("Q\u0301 \u00A35");

        // Assert
        Assert.Equal(["\u00E9", "Q\u0301", "\u00A3"], font.Coverage.Missing);
        Assert.False(font.Coverage.IsComplete);
        Assert.False(font.Coverage.HasUnsupportedText);
    }

    [Fact(Skip = "No TrueType font is installed.", SkipUnless = nameof(IsArialUsable))]
    public void FindInstalled_ShouldFindAFontWithTheCharacters_OrNone()
    {
        // Act: a pound sign, and a code point that never is a character.
        var fonts = PdfFontSet.FindInstalled("Pay \u00A35".Where(character => character != ' '));
        var none = PdfFontSet.FindInstalled("\uFDD0");

        // Assert
        Assert.NotNull(fonts.Regular);
        Assert.Null(none);
    }

    [Fact]
    public void Prepare_WhenTheFontHasNoGlyphForAnInvisibleCharacter_ShouldLeaveItOut()
    {
        // Arrange
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontFace.FromStandard(builder, Standard14Font.Helvetica);

        // Act
        // A byte order mark, then a heart with the variation selector that shows it as an emoji, and an emoji.
        var byteOrderMark = font.Prepare("\U0000FEFFQueue");
        var emoji = font.Prepare("\U00002764\U0000FE0F \U0001F600");

        // Assert
        Assert.Equal("Queue", byteOrderMark);
        Assert.Equal("? ?", emoji);
    }

    [Fact]
    public void Prepare_WhenAnAccentFollowsItsLetter_ShouldWriteTheLetterWithoutTheAccentTheFontLacks()
    {
        // Arrange
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontFace.FromStandard(builder, Standard14Font.Helvetica);

        // Act
        // An e and a combining acute accent, then half of a surrogate pair, which cannot be normalized.
        var text = font.Prepare("Cafe\U00000301 \uD800");

        // Assert
        Assert.Equal("Cafe ?", text);
    }

    [Fact]
    public void Prepare_WhenAnAccentFollowsItsLetter_ShouldWriteTheAccentedLetterOfTheFont()
    {
        // Arrange
        Assert.SkipWhen(PdfFontSet.GetInstalled("Arial").Regular is null, "No TrueType font is installed.");

        using var builder = new PdfDocumentBuilder();
        var font = PdfFontSet.GetInstalled("Arial").CreateRegular(builder);

        // Act
        var text = font.Prepare("Cafe\U00000301");

        // Assert
        Assert.Equal("Caf\U000000E9", text);
    }

    // The skip is decided before the test runs: a skip thrown from inside a test is reported as a failure on CI.
    [Fact(Skip = "Georgia is not installed.", SkipUnless = nameof(IsGeorgiaInstalled))]
    public void Measure_WhenTheFontListsItsMacRomanCharactersFirst_ShouldGiveTheWidthsThePdfIsWrittenWith()
    {
        // Arrange
        using var builder = new PdfDocumentBuilder();
        var font = PdfFontFace.FromTrueType(builder, File.ReadAllBytes(_georgiaPath), simulatesBold: false);
        var text = font.Prepare(new string(Enumerable.Range(0xC0, 64).Select(code => (char)code).ToArray()));

        // Act
        font.Write(builder.AddPage(PageSize.A4), text, 10, 20, 700);

        // Assert
        using var pdf = PdfDocument.Open(builder.Build());
        var letters = pdf.GetPage(1).Letters;

        Assert.Equal(64, letters.Count);
        Assert.All(letters, letter => Assert.Equal(font.Measure(letter.Value[0], 10), letter.Width, 0.001));
    }
}
