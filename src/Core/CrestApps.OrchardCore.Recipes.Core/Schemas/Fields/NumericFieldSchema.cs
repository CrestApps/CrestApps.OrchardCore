using System.Globalization;
using System.Text.Json.Nodes;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Fields;

/// <summary>
/// Represents the numeric field schema.
/// </summary>
public sealed class NumericFieldSchema : FieldSchemaDefinitionBase
{
    public override string Name { get; } = "NumericField";

    protected override JsonSchemaBuilder BuildSettingsCore()
    {
        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("NumericFieldSettings", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Properties(
                        ("Hint", new JsonSchemaBuilder().Type(SchemaValueType.String)),
                        ("Required", new JsonSchemaBuilder().Type(SchemaValueType.Boolean)),
                        ("Scale", new JsonSchemaBuilder().Type(SchemaValueType.Integer)),
                        ("Minimum", new JsonSchemaBuilder().AnyOf(
                            new JsonSchemaBuilder().Type(SchemaValueType.Number),
                            new JsonSchemaBuilder().Type(SchemaValueType.Null))),
                        ("Maximum", new JsonSchemaBuilder().AnyOf(
                            new JsonSchemaBuilder().Type(SchemaValueType.Number),
                            new JsonSchemaBuilder().Type(SchemaValueType.Null))),
                        ("Placeholder", new JsonSchemaBuilder().Type(SchemaValueType.String)),
                        ("DefaultValue", new JsonSchemaBuilder().Type(SchemaValueType.String)))
                    .AdditionalProperties(false)))
            .AdditionalProperties(true);
    }

    /// <inheritdoc/>
    protected override ValueTask<JsonSchemaBuilder> BuildFieldSchemaAsync(ContentFieldSchemaContext context, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(BuildFieldSchema(DescribeLimits(context.ContentPartFieldDefinition?.Settings?["NumericFieldSettings"] as JsonObject)));

    protected override JsonSchemaBuilder BuildFieldSchemaCore()
        => BuildFieldSchema("The number.");

    // The field refuses a number outside its settings, so whoever writes one has to know them first.
    private static string DescribeLimits(JsonObject settings)
    {
        var scale = settings?["Scale"]?.ToString() is { } value && int.TryParse(value, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var description = scale > 0
            ? $"The number, with at most {scale} decimals."
            : "A whole number: the field refuses decimals until its Scale setting is raised. Never write a price in cents to make it fit.";

        if (settings?["Minimum"]?.ToString() is { Length: > 0 } minimum)
        {
            description += $" At least {minimum}.";
        }

        if (settings?["Maximum"]?.ToString() is { Length: > 0 } maximum)
        {
            description += $" At most {maximum}.";
        }

        return description;
    }

    private static JsonSchemaBuilder BuildFieldSchema(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Value", new JsonSchemaBuilder().Description(description).AnyOf(
                    new JsonSchemaBuilder().Type(SchemaValueType.Number),
                    new JsonSchemaBuilder().Type(SchemaValueType.Null))))
            .AdditionalProperties(true);
}
