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

    [Theory]
    [InlineData("Price", true)]
    [InlineData("DeliveryFee", true)]
    [InlineData("Unit costs", true)]
    [InlineData("Priority", false)]
    [InlineData("Coffee", false)]
    [InlineData("Seats", false)]
    public void APrice_IsKnownByItsName(string name, bool expected)
        => Assert.Equal(expected, NumericFieldScale.IsPrice(name, null));

    [Fact]
    public async Task APriceSavedForWholeNumbersOnly_GetsANote()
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
            ["settings"] = JsonNode.Parse("""{ "NumericFieldSettings": { "Scale": 0 } }"""),
        });

        // Assert
        Assert.Contains("a price such as 4.50 is refused", AgentToolTestContext.ReadJson(result).GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ARecipe_GivesItsPricesAScale_AndLeavesTheRest()
    {
        // Arrange
        var recipe = JsonNode.Parse("""
            {
              "steps": [{ "name": "ContentDefinition", "ContentParts": [{ "Name": "Drink", "ContentPartFieldDefinitionRecords": [
                { "FieldName": "NumericField", "Name": "Price" },
                { "FieldName": "NumericField", "Name": "Cost", "Settings": { "NumericFieldSettings": { "Scale": 3 } } },
                { "FieldName": "NumericField", "Name": "Seats", "Settings": {} },
                { "FieldName": "TextField", "Name": "Fee", "Settings": {} }
              ] }] }]
            }
            """);

        // Act
        var names = NumericFieldScale.AddToPrices(recipe);

        // Assert
        var fields = recipe["steps"][0]["ContentParts"][0]["ContentPartFieldDefinitionRecords"];

        Assert.Equal(["Price"], names);
        Assert.Equal(2, fields[0]["Settings"]["NumericFieldSettings"]["Scale"].GetValue<int>());
        Assert.Equal(3, fields[1]["Settings"]["NumericFieldSettings"]["Scale"].GetValue<int>());
        Assert.Null(fields[2]["Settings"]["NumericFieldSettings"]);
        Assert.Null(fields[3]["Settings"]["NumericFieldSettings"]);
    }

    [Fact]
    public void ADefinition_ShowsAScaleOfZero()
    {
        // Arrange
        var definition = JsonNode.Parse("""{ "Parts": [{ "PartDefinition": { "Fields": [{ "Name": "Price", "FieldDefinition": { "Name": "NumericField" } }, { "Name": "Notes", "FieldDefinition": { "Name": "TextField" } }] } }] }""");

        // Act
        NumericFieldScale.Show(definition);

        // Assert
        var fields = definition["Parts"][0]["PartDefinition"]["Fields"];

        Assert.Equal(0, fields[0]["Settings"]["NumericFieldSettings"]["Scale"].GetValue<int>());
        Assert.Null(fields[1]["Settings"]);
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
