using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

/// <summary>
/// Contact details and currencies are only found where they are written, and never made up.
/// </summary>
public sealed class WrittenDetailsTests
{
    [Theory]
    [InlineData("We are at 214 Alder Street, Portland.", "address")]
    [InlineData("Find us at 1 Main St", "address")]
    [InlineData("we are at 60 5th avenue in the city", "address")]
    [InlineData("Nous sommes au 12 rue de la Paix", "address")]
    [InlineData("Wir sind in der Hauptstraße 5", "address")]
    [InlineData("We're open every day from 7am to 6pm", "hours")]
    [InlineData("Hours: Mon-Fri 7:00 - 18:00", "hours")]
    [InlineData("Open daily 7 to 7pm", "hours")]
    [InlineData("Täglich 9 bis 17 Uhr", "hours")]
    [InlineData("Call (503) 555-0142", "phone")]
    [InlineData("Phone 555 0100", "phone")]
    [InlineData("+44 20 7946 0958", "phone")]
    [InlineData("+15035550142", "phone")]
    [InlineData("Write to hello@example.com.", "email")]

    // What only looks like one.
    [InlineData("Latte art, January 15 2027 from 6pm to 8pm", null)]
    [InlineData("The date is 2027-01-15 or 15.01.2027", null)]
    [InlineData("Open from 1990 - 2020", null)]
    [InlineData("Three drinks at $3.00, $4.50 and $5.00", null)]
    [InlineData("A budget of 10,000,000 and 12 events", null)]
    [InlineData("The item 49nrg0ceza0exytbqzem7c77nx", null)]
    [InlineData("30 seats in a beautiful place, 5 minutes on the way to work", null)]
    [InlineData("I want 3 pages and 2 menus with 10 pictures of the street", null)]
    [InlineData(null, null)]
    public void AContactDetail_IsQuoted(string text, string expected)
    {
        var found = WrittenDetails.FindContactDetails([text]);

        if (expected is null)
        {
            Assert.Empty(found);
        }
        else
        {
            var (name, quote) = Assert.Single(found);
            Assert.Equal(expected, name);
            Assert.Equal(text, quote);
        }
    }

    [Theory]
    [InlineData("Contact form messages go to admin@example.com.", true)]
    [InlineData("Send the messages from the form to admin@example.com", true)]
    [InlineData("Bookings should be e-mailed to admin@example.com", true)]
    [InlineData("Die Nachrichten gehen an admin@example.com", true)]
    [InlineData("Email us at admin@example.com or use the contact form.", false)]
    [InlineData("E-mail: admin@example.com. Contact form messages go to admin@example.com", false)]
    [InlineData("Form messages go to admin@example.com. Show admin@example.com in the footer.", false)]
    [InlineData("Write to admin@example.com.", false)]
    [InlineData("Messages from visitors go to admin@example.com", true)]
    [InlineData("For bookings, e-mail admin@example.com", false)]
    [InlineData("Visitors can send a message to admin@example.com", false)]
    [InlineData("Fill in the form or write to admin@example.com", false)]
    public void AnAddressForTheMessagesOfAForm_IsNotForVisitors(string text, bool isPrivate)
    {
        // Act
        var found = WrittenDetails.FindContactDetails([text]);
        var emails = WrittenDetails.FindPrivateEmails([text]);

        // Assert
        Assert.Equal(!isPrivate, found.ContainsKey("email"));
        Assert.Equal(isPrivate ? ["admin@example.com"] : [], emails);
        Assert.Equal(isPrivate ? "admin@example.com" : null, WrittenDetails.FindEmail("Write to ADMIN@example.com, please", emails));
        Assert.Null(WrittenDetails.FindEmail("Write to other-admin@example.com", emails));
    }

    [Fact]
    public void TheFirstTextWithADetailCounts_AndALongSentenceIsCut()
    {
        var found = WrittenDetails.FindContactDetails(["We moved to 9 Oak Road.", "We are at 214 Alder Street.", $"{new string('a', 300)} hello@example.com {new string('b', 300)}"]);

        Assert.Equal("We moved to 9 Oak Road.", found["address"]);
        Assert.Contains("hello@example.com", found["email"], StringComparison.Ordinal);
        Assert.InRange(found["email"].Length, 20, 170);
    }

    [Theory]
    [InlineData("Latte $4.50, Mocha $5.00", "$")]
    [InlineData("Latte $ 4.5", "$")]
    [InlineData("Latte 4,50 €", "€")]
    [InlineData("Latte US$4.50", "US$")]
    [InlineData("Catering £1,250.00", "£")]
    [InlineData("Catering 1.250,00 €", "€")]

    // No price of the site is written with it, so it may be about something else.
    [InlineData("We have a budget of $900", null)]
    [InlineData("Latte 4.50", null)]
    [InlineData("Latte $4.50 or 4.50 €", null)]
    [InlineData("Latte $14.50", null)]
    [InlineData(null, null)]
    public void TheSignOfPrices_IsTheOneWrittenWithAPriceOfTheSite(string text, string expected)
    {
        ThemeStarterDesignPrice[] prices = [new("Latte", 4.5m), new("Mocha", 5m), new("Catering", 1250m)];

        Assert.Equal(expected, WrittenDetails.FindPriceSign([text], prices));
        Assert.Null(WrittenDetails.FindPriceSign([text], []));
    }

    // A long text must not make the tool fail or wait.
    [Theory]
    [InlineData("1 ")]
    [InlineData("12 a ")]
    [InlineData("1a a a a a ")]
    [InlineData("12-34.")]
    [InlineData("a.")]
    [InlineData("a@a.")]
    [InlineData("via a ")]
    [InlineData("1,1.")]
    [InlineData("mon - ")]
    [InlineData("<script>")]
    [InlineData("<!--")]
    [InlineData("(1")]
    public void ALongText_IsReadInTime(string part)
    {
        var text = string.Concat(Enumerable.Repeat(part, 20_000 / part.Length));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        WrittenDetails.FindContactDetails([text, WrittenDetails.ReadPage(text)]);
        WrittenDetails.FindPriceSign([text], [new("Latte", 4.5m)]);

        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void ThePageOfASite_IsReadBlockByBlock()
    {
        var text = WrittenDetails.ReadPage("<style>.a{width:1px}</style><p>214 Alder Street</p><!-- 9 Oak Road --><p>Open daily, 7am &ndash; 6pm</p><script>var a = 'x@example.com';</script>");
        var found = WrittenDetails.FindContactDetails([text]);

        Assert.Equal("214 Alder Street", found["address"]);
        Assert.Equal("Open daily, 7am – 6pm", found["hours"]);
        Assert.Equal(2, found.Count);
    }
}
