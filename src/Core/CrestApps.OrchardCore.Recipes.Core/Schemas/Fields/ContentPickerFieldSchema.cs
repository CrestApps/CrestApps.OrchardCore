using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Fields;

/// <summary>
/// Represents the content picker field schema.
/// </summary>
public sealed class ContentPickerFieldSchema : FieldSchemaDefinitionBase
{
    public override string Name { get; } = "ContentPickerField";

    protected override JsonSchemaBuilder BuildSettingsCore()
    {
        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("ContentPickerFieldSettings", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Properties(
                        ("Hint", new JsonSchemaBuilder().Type(SchemaValueType.String)),
                        ("Required", new JsonSchemaBuilder().Type(SchemaValueType.Boolean)),
                        ("Multiple", new JsonSchemaBuilder().Type(SchemaValueType.Boolean)),
                        ("DisplayAllContentTypes", new JsonSchemaBuilder().Type(SchemaValueType.Boolean)),
                        ("DisplayedContentTypes", new JsonSchemaBuilder()
                            .Type(SchemaValueType.Array)
                            .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))),
                        ("DisplayedStereotypes", new JsonSchemaBuilder()
                            .Type(SchemaValueType.Array)
                            .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))),
                        ("Placeholder", new JsonSchemaBuilder().Type(SchemaValueType.String)),
                        ("TitlePattern", new JsonSchemaBuilder().Type(SchemaValueType.String)))
                    .AdditionalProperties(false)),
                ("ContentPickerFieldLuceneEditorSettings", SearchEditorSettings("Lucene")),
                ("ContentPickerFieldElasticEditorSettings", SearchEditorSettings("Elasticsearch")))
            .AdditionalProperties(true);
    }

    private static JsonSchemaBuilder SearchEditorSettings(string provider)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Index", new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Description($"The {provider} index the editor searches, when 'Editor' in 'ContentPartFieldSettings' is '{provider}'.")),
                ("Indices", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The indexes offered by the settings editor. Omit it from recipes.")))
            .AdditionalProperties(false);

    protected override JsonSchemaBuilder BuildFieldSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("ContentItemIds", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))))
            .AdditionalProperties(true);
}
