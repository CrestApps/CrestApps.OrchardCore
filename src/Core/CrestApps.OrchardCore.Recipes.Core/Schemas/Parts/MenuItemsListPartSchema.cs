using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the MenuItemsListPart, which holds the items of a menu.
/// </summary>
public sealed class MenuItemsListPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "MenuItemsListPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("MenuItems", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object([("ContentType", RecipeStepSchemaBuilders.String().Description("The content type of the item."))], ["ContentType"])).Description("The menu items, as content items such as 'LinkMenuItem'. An item that has a MenuItemsListPart of its own holds nested items.")),
        ]);
}
