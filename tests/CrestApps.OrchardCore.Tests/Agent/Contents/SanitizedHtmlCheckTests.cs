using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Tests.Agent.ContentTypes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Infrastructure.Html;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// A model is told what the site takes out of the HTML it saves, because the item is saved without an error.
/// </summary>
public sealed class SanitizedHtmlCheckTests
{
    [Fact]
    public void GetRemoved_NamesWhatIsGone_AndNotWhatIsWrittenDifferently()
    {
        // Act
        var removed = SanitizedHtmlCheck.GetRemoved(
            """<DIV Class=a onclick="go(1 > 0)">Hi<br/><!-- <form> --></DIV><form action='#'><input name=x></form><p>1 &lt; 2</p>""",
            """<div class="a">Hi<br></div><p>1 &lt; 2</p>""");

        // Assert
        Assert.Equal(["<form>", "<input>", "the attribute action", "the attribute name", "the attribute onclick"], removed);
    }

    [Fact]
    public void GetRemoved_CountsTheOnesThatAreLeft()
    {
        // Act & Assert
        Assert.Equal(["<iframe>"], SanitizedHtmlCheck.GetRemoved("<iframe></iframe><iframe></iframe>", "<iframe></iframe>"));
        Assert.Empty(SanitizedHtmlCheck.GetRemoved("<b>Hi</b>", "<b>Hi</b>"));
        Assert.Empty(SanitizedHtmlCheck.GetRemoved(null, null));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task GetNote_FollowsTheSettingOfThePart_AndSaysHowToAddAForm(bool isSanitized, bool hasNote)
    {
        // Arrange
        var store = new ContentDefinitionTestStore();
        store.AddPart("HtmlBodyPart");
        store.AddType("RawHtml", type => type.WithPart("HtmlBodyPart", part => part.WithSettings(new HtmlBodyPartSettings { SanitizeHtml = isSanitized })));
        store.AddType("Page");
        var sanitizer = new Mock<IHtmlSanitizerService>();
        sanitizer.Setup(service => service.Sanitize(It.IsAny<string>())).Returns("<h2>Contact</h2>");
        using var services = new ServiceCollection()
            .AddSingleton(store.Manager.Object)
            .AddSingleton(sanitizer.Object)
            .BuildServiceProvider();
        var page = JsonNode.Parse("""{ "ContentType": "Page", "FlowPart": { "Widgets": [ { "ContentType": "RawHtml", "HtmlBodyPart": { "Html": "<h2>Contact</h2><form></form>" } } ] } }""").AsObject();

        // Act
        var note = await SanitizedHtmlCheck.GetNoteAsync(services, page, "Page");

        // Assert
        Assert.Equal(hasNote, note is not null);

        if (hasNote)
        {
            Assert.Contains("<form> (in HtmlBodyPart)", note, StringComparison.Ordinal);
            Assert.Contains("addFormToContentItem", note, StringComparison.Ordinal);
        }
    }

    // The settings of the HTML module, which are stored under the name of the class.
    private sealed class HtmlBodyPartSettings
    {
        public bool SanitizeHtml { get; set; }
    }
}
