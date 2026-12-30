using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;

namespace CrestApps.OrchardCore.Tests.Agent.ContentTypes;

/// <summary>
/// Orchard Core's Numeric field takes no decimals until its scale says so, and a model that meets the refusal of a price of
/// 4.50 stores 450. A new field takes two, and a refusal says to change the field and not the number.
/// </summary>
public sealed class NumericFieldScaleTests
{
    [Theory]
    [InlineData(null, 2)]
    [InlineData("""{ "NumericFieldSettings": { "Required": true } }""", 2)]
    [InlineData("""{ "NumericFieldSettings": { "Scale": 0 } }""", 0)]
    public async Task ANewNumericField_TakesTwoDecimals_UnlessTheCallSaysOtherwise(string settings, int expected)
    {
        // Arrange
        var store = new ContentDefinitionTestStore();
        store.AddType("Drink");
        using var services = store.BuildServices(new NumericField());

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveContentPartFieldTool(), services, new()
        {
            ["part"] = "Drink",
            ["displayName"] = "Price",
            ["fieldType"] = "NumericField",
            ["settings"] = settings is null ? null : JsonNode.Parse(settings),
        });

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("saved").GetBoolean());
        Assert.Equal(expected, Assert.Single(store.PartNamed("Drink").Fields).Settings["NumericFieldSettings"]["Scale"].GetValue<int>());
    }

    [Theory]
    [InlineData(0, "4.5", true)]
    [InlineData(0, "450", false)]
    [InlineData(2, "4.50", false)]
    [InlineData(2, "4.555", true)]
    public async Task ANumberWithTooManyDecimals_GetsAdviceToRaiseTheScale(int scale, string number, bool expected)
    {
        // Arrange
        var store = new ContentDefinitionTestStore();
        store.AddPart("Drink", part => part.WithField("Price", field => field.OfType("NumericField").WithSettings(new NumericFieldSettings { Scale = scale })));
        store.AddType("Drink", type => type.WithPart("Drink", store.PartNamed("Drink"), _ => { }));
        store.AddType("Menu");
        var payload = JsonNode.Parse($$"""{ "BagPart": { "ContentItems": [ { "ContentType": "Drink", "Drink": { "Price": { "Value": {{number}} } } } ] } }""").AsObject();

        // Act
        var advice = await NumericFieldScale.GetAdviceAsync(store.Manager.Object, payload, "Menu");

        // Assert
        Assert.Equal(expected, advice is not null);

        if (expected)
        {
            Assert.Contains($"Price of Drink (Scale {scale})", advice, StringComparison.Ordinal);
            Assert.Contains("Do not change a number", advice, StringComparison.Ordinal);
        }
    }

    private sealed class NumericField : ContentField
    {
    }

    // The settings of the Content fields module, which are stored under the name of the class.
    private sealed class NumericFieldSettings
    {
        public int Scale { get; set; }
    }
}
