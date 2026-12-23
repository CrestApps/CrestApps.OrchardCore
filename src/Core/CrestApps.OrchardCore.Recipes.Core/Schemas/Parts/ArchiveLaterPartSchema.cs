using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the ArchiveLaterPart, which archives a content item at a given time.
/// </summary>
public sealed class ArchiveLaterPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "ArchiveLaterPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("ScheduledArchiveUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The UTC date and time when the content item is archived.")),
        ]);
}
