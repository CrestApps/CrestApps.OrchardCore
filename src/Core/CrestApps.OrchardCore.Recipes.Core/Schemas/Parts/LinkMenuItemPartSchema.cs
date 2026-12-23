using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the LinkMenuItemPart, which renders a link in a menu.
/// </summary>
public sealed class LinkMenuItemPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "LinkMenuItemPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Url", RecipeStepSchemaBuilders.String().Description("The URL of the link. Use '~/' for the root of the site.")),
            ("Target", RecipeStepSchemaBuilders.String().Examples("_blank", "_self", "_parent", "_top").Description("The target attribute of the link.")),
        ]);
}
