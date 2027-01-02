using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Search;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Tests.Agent.Search;

/// <summary>
/// Orchard Core's full text holds the title and the body. The words of widgets and text fields are added to it, and a
/// template that someone wrote stays.
/// </summary>
public sealed class SearchableTextTests
{
    [Fact]
    public void WidgetsNestedItemsAndTextFields_AreInTheText()
    {
        // Arrange
        var fields = new ContentPartDefinitionBuilder().Named("Drink")
            .WithField("Notes", field => field.OfType("TextField"))
            .WithField("Story", field => field.OfType("HtmlField"))
            .WithField("Price", field => field.OfType("NumericField"))
            .Build();
        var definition = new ContentTypeDefinitionBuilder().WithName("Drink")
            .WithPart("Drink", fields, _ => { })
            .WithPart("FlowPart")
            .WithPart("Slides", new ContentPartDefinition("BagPart"), _ => { })
            .Build();

        // Act
        var settings = SearchableText.GetSettings(definition)[SearchableText.SettingsName];

        // Assert
        Assert.True(settings["IncludeFullTextTemplate"].GetValue<bool>());
        Assert.Equal(
            [
                "{{ ContentItem.Content.Drink.Notes.Text }}",
                "{{ ContentItem.Content.Drink.Story.Html }}",
                "{{ ContentItem.Content.FlowPart.Widgets | full_text }}",
                "{{ ContentItem.Content.Slides.ContentItems | full_text }}",
            ],
            settings["FullTextTemplate"].GetValue<string>().Split('\n'));
        Assert.True(SearchableText.HasNestedItems(definition));
    }

    [Theory]
    [InlineData("""{ "FullTextAspectSettings": { "IncludeFullTextTemplate": true, "FullTextTemplate": "Mine" } }""")]
    [InlineData("""{ "FullTextAspectSettings": { "IncludeFullTextTemplate": false, "FullTextTemplate": "Mine, turned off" } }""")]
    public void ATemplateSomeoneWrote_Stays(string settings)
    {
        // Arrange
        var definition = new ContentTypeDefinitionBuilder().WithName("Page").WithPart("FlowPart").MergeSettings(JsonNode.Parse(settings).AsObject()).Build();

        // Assert
        Assert.Null(SearchableText.GetSettings(definition));
    }

    [Fact]
    public void ATypeWithOnlyATitleOrABody_NeedsNothing()
        => Assert.Null(SearchableText.GetSettings(new ContentTypeDefinitionBuilder().WithName("Article").WithPart("TitlePart").WithPart("HtmlBodyPart").Build()));
}
