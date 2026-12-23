using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Recipes.Core.Schemas;
using CrestApps.OrchardCore.Surveys.Core.Schemas;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Taxation.Deployments;
using CrestApps.OrchardCore.Taxation.Schemas;
using Json.Schema;

namespace CrestApps.OrchardCore.Tests.Core.Schemas;

/// <summary>
/// The schemas of stored records describe every member they are given, each with its own description, and take a value as
/// Orchard Core's serializer writes it.
/// </summary>
public sealed class RecordSchemaTests
{
    [Theory]
    [InlineData("\"Weekly\"", true)]
    [InlineData("1", true)]
    [InlineData("\"Never\"", false)]
    [InlineData("99", false)]
    [InlineData("null", false)]
    public void Choice_TakesANameOrANumberOfTheEnumeration(string json, bool expected)
        => Assert.Equal(expected, IsValid(RecordSchemaBuilders.Choice<Pace>("How often."), json));

    [Fact]
    public void Choice_WhenOptional_TakesNull()
    {
        Assert.True(IsValid(RecordSchemaBuilders.Choice<Pace>("How often.", optional: true), "null"));
        Assert.False(IsValid(RecordSchemaBuilders.Choice<Pace>("How often.", optional: true), "\"Never\""));
    }

    [Fact]
    public void Choice_OfFlags_TakesACombination()
        => Assert.True(IsValid(RecordSchemaBuilders.Choice<Marks>("What it shows."), "\"Dot, Line\""));

    [Fact]
    public void SurveyRecord_KeepsTheMembersOfTheModel_AndTheOnesTheStepAdds()
    {
        // Act
        var schema = SurveyModelSchemaBuilder.BuildRecord(
            typeof(SurveyTemplate),
            [(nameof(SurveyTemplate.Name), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The step's own.")), ("OwnerUserName", new JsonSchemaBuilder().Type(SchemaValueType.String))],
            nameof(SurveyTemplate.Definition));
        var properties = ToNode(schema)["properties"].AsObject();

        // Assert
        Assert.True(properties.ContainsKey(nameof(SurveyTemplate.Title)));
        Assert.True(properties.ContainsKey("OwnerUserName"));
        Assert.False(properties.ContainsKey(nameof(SurveyTemplate.Definition)));
        Assert.Equal("The step's own.", properties[nameof(SurveyTemplate.Name)]["description"].GetValue<string>());
    }

    [Fact]
    public async Task TaxRule_DescribesEachAmountAndDateByItself()
    {
        // Act
        var schema = await new TaxRuleRecipeStep().GetSchemaAsync(TestContext.Current.CancellationToken);
        var properties = JsonNode.Parse(schema.Root.Source.GetRawText())["properties"][TaxationDeploymentSteps.TaxRuleEntries]["items"]["properties"].AsObject();

        // Assert
        string[] members = ["Rate", "FixedAmount", "MinimumAmount", "MaximumAmount", "EffectiveFromUtc", "EffectiveToUtc"];

        Assert.Equal(members.Length, members.Select(member => properties[member]["description"].GetValue<string>()).Distinct().Count());
        Assert.StartsWith("The rate applied by the rule", properties["Rate"]["description"].GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TaxRule_TakesWhatADeploymentStepWrites()
    {
        // Arrange. A deployment writes every member, the empty ones as null, and an empty list when there are no rules.
        var schema = await new TaxRuleRecipeStep().GetSchemaAsync(TestContext.Current.CancellationToken);
        var step = new JsonObject
        {
            ["name"] = TaxationDeploymentSteps.TaxRule,
            [TaxationDeploymentSteps.TaxRuleEntries] = new JsonArray(new JsonObject
            {
                ["Name"] = "State tax",
                ["TaxCode"] = null,
                ["CategoryCode"] = null,
                ["TaxTableId"] = null,
                ["CustomerType"] = null,
                ["Rate"] = 0.07m,
                ["FixedAmount"] = null,
                ["EffectiveFromUtc"] = "2026-01-01T00:00:00Z",
                ["EffectiveToUtc"] = null,
            }),
        };
        var empty = new JsonObject { ["name"] = TaxationDeploymentSteps.TaxRule, [TaxationDeploymentSteps.TaxRuleEntries] = new JsonArray() };

        // Assert
        Assert.True(schema.Evaluate(JsonSerializer.SerializeToElement(step)).IsValid);
        Assert.True(schema.Evaluate(JsonSerializer.SerializeToElement(empty)).IsValid);
    }

    private static bool IsValid(JsonSchemaBuilder builder, string json)
    {
        using var document = JsonDocument.Parse(json);

        return builder.Build().Evaluate(document.RootElement).IsValid;
    }

    private static JsonObject ToNode(JsonSchemaBuilder builder)
        => JsonNode.Parse(builder.Build().Root.Source.GetRawText()).AsObject();

    private enum Pace
    {
        Daily,
        Weekly,
    }

    [Flags]
    private enum Marks
    {
        None = 0,
        Dot = 1,
        Line = 2,
    }
}
