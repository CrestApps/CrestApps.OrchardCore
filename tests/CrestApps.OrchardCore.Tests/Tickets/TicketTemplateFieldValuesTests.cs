using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Tickets.Templates;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Builders;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// A ticket template keeps the values its ticket type's own fields were given in the field editors, and nothing else of
/// the ticket being edited.
/// </summary>
public sealed class TicketTemplateFieldValuesTests
{
    [Fact]
    public void FieldValuesOf_KeepsOnlyTheValuesOfTheTypesFields()
    {
        // Arrange
        var fieldsPart = new ContentPartDefinitionBuilder()
            .Named("Incident")
            .WithField("Model", field => field.OfType("TextField"))
            .WithField("Site", field => field.OfType("TextField"))
            .Build();
        var type = new ContentTypeDefinitionBuilder()
            .WithName("Incident")
            .WithPart("Incident", fieldsPart, part => { })
            .WithPart("TitlePart")
            .Build();
        var item = new ContentItem { ContentType = "Incident" };

        item.Merge(JsonNode.Parse("""
            {
                "Incident": { "Model": { "Text": "X200" }, "Other": { "Text": "not a field" } },
                "TitlePart": { "Title": "Boiler down" }
            }
            """));

        // Act
        var values = TicketTemplateDisplayDriver.FieldValuesOf(item, type);

        // Assert
        Assert.Equal("X200", values["Incident"]?["Model"]?["Text"]?.GetValue<string>());
        Assert.Null(values["Incident"]?["Other"]);
        Assert.Null(values["Incident"]?["Site"]);
        Assert.Null(values["TitlePart"]);
    }

    [Fact]
    public void FieldValuesOf_IsNull_WhenNoFieldHasAValue()
    {
        // Arrange
        var type = new ContentTypeDefinitionBuilder().WithName("Incident").WithPart("TitlePart").Build();

        // Act and assert
        Assert.Null(TicketTemplateDisplayDriver.FieldValuesOf(new ContentItem { ContentType = "Incident" }, type));
    }
}
