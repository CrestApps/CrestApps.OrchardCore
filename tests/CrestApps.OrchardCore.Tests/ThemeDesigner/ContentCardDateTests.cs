using System.Globalization;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ContentCardDateTests
{
    [Theory]
    [InlineData("January 15 2027 at 6pm", "2027-01-15T18:00", true)]
    [InlineData("January 15, 2027, 6 PM", "2027-01-15T18:00", true)]
    [InlineData("Friday, January 15th, 2027 @ 6:30 p.m.", "2027-01-15T18:30", true)]
    [InlineData("Fri. Jan. 15, 2027 18:30", "2027-01-15T18:30", true)]
    [InlineData("15 January 2027", "2027-01-15T00:00", false)]
    [InlineData("2027-01-15", "2027-01-15T00:00", false)]
    [InlineData("2027-01-15T18:30", "2027-01-15T18:30", true)]
    [InlineData("12 AM January 15 2027", null, false)]
    [InlineData("03/04/2027", null, false)]
    [InlineData("January 15", null, false)]
    [InlineData("January 32 2027", null, false)]
    [InlineData("Every Friday", null, false)]
    [InlineData("January 15 2027, 6pm to 8pm", null, false)]
    [InlineData("", null, false)]
    [InlineData(null, null, false)]
    public void Read_KnowsADateWithOneMeaning(string text, string expected, bool hasTime)
    {
        var read = ContentCardDate.Read(text, CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal(expected, read?.Date.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture));
        Assert.Equal(hasTime, read?.HasTime ?? false);
    }

    [Theory]
    [InlineData("fr-FR", "vendredi 15 janvier 2027 à 18:30")]
    [InlineData("de-DE", "Freitag, 15. Januar 2027, 18:30")]
    [InlineData("de-DE", "January 15, 2027 6:30 PM")]
    [InlineData("ar-SA", "January 15, 2027 6:30 PM")]
    public void Read_KnowsTheLanguageOfTheSite_AndEnglish(string culture, string text)
        => Assert.Equal(new DateTime(2027, 1, 15, 18, 30, 0), ContentCardDate.Read(text, CultureInfo.GetCultureInfo(culture))?.Date);
}
