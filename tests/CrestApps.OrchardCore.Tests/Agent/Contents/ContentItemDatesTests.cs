using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The content tools take and show Date Time fields in the site's time zone, eight hours behind UTC here, and store them in UTC.
/// </summary>
public sealed class ContentItemDatesTests
{
    [Fact]
    public async Task LocalTimes_AreStoredInUtc_AndReadBackAsTheyWereGiven()
    {
        // Arrange
        var services = CreateServices();
        var payload = Parse("""
            {
              "ContentType": "Page",
              "Page": { "Starts": { "Value": "2027-01-15T18:00:00Z" }, "Day": { "Value": "2027-01-15" }, "Note": { "Text": "2027-01-15T18:00:00Z" }, "Ends": { "Value": null } },
              "BagPart": { "ContentItems": [ { "ContentType": "Page", "Page": { "starts": { "value": "2027-07-01T09:00" } } }, { "ContentType": "Gone", "Page": { "Starts": { "Value": "as it was" } } } ] }
            }
            """);

        // Act
        var error = await ContentItemDates.ToUtcAsync(services, payload, "Page");
        var stored = payload.DeepClone();
        await ContentItemDates.ToLocalAsync(services, payload, "Page");
        var shown = payload.DeepClone();
        await ContentItemDates.ToUtcAsync(services, payload, "Page");

        // Assert
        Assert.Null(error);
        Assert.Equal("2027-01-16T02:00:00Z", stored["Page"]["Starts"]["Value"].ToString());
        Assert.Equal("2027-01-15", stored["Page"]["Day"]["Value"].ToString());
        Assert.Equal("2027-01-15T18:00:00Z", stored["Page"]["Note"]["Text"].ToString());
        Assert.Null(stored["Page"]["Ends"]["Value"]);
        Assert.Equal("2027-07-01T16:00:00Z", stored["BagPart"]["ContentItems"][0]["Page"]["starts"]["value"].ToString());
        Assert.Equal("as it was", stored["BagPart"]["ContentItems"][1]["Page"]["Starts"]["Value"].ToString());
        Assert.StartsWith("2027-01-15T18:00:00", shown["Page"]["Starts"]["Value"].ToString(), StringComparison.Ordinal);
        Assert.True(JsonNode.DeepEquals(stored, payload));
    }

    [Fact]
    public async Task ATimeThatCannotBeRead_IsNamed_AndNothingChanges()
    {
        // Arrange
        var payload = Parse("""{ "Page": { "Starts": { "Value": "2027-01-15T18:00" }, "Ends": { "Value": "6pm" } } }""");
        var before = payload.DeepClone();

        // Act
        var error = await ContentItemDates.ToUtcAsync(CreateServices(), payload, "Page");

        // Assert
        Assert.StartsWith("Nothing was saved: Ends of Page takes", error, StringComparison.Ordinal);
        Assert.Contains("'6pm'", error, StringComparison.Ordinal);
        Assert.True(JsonNode.DeepEquals(before, payload));
    }

    private static JsonObject Parse(string json)
        => JsonNode.Parse(json).AsObject();

    private static ServiceProvider CreateServices()
    {
        var part = new ContentPartDefinitionBuilder().Named("Page")
            .WithField("Starts", field => field.OfType("DateTimeField"))
            .WithField("Ends", field => field.OfType("DateTimeField"))
            .WithField("Day", field => field.OfType("DateField"))
            .WithField("Note", field => field.OfType("TextField"))
            .Build();
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Page"))
            .ReturnsAsync(new ContentTypeDefinition("Page", "Page", [new ContentTypePartDefinition("Page", part, [])], []));

        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(clock => clock.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<ITimeZone>(timeZone => timeZone.TimeZoneId == "America/Los_Angeles"));
        localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, zone));

        return new ServiceCollection().AddSingleton(definitions.Object).AddSingleton(localClock.Object).BuildServiceProvider();
    }
}
