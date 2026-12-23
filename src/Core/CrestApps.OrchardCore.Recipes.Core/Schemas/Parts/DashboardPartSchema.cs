using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the DashboardPart, which places a widget on the admin dashboard.
/// </summary>
public sealed class DashboardPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "DashboardPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Position", RecipeStepSchemaBuilders.Number().Description("The position of the widget among the widgets of the dashboard.")),
            ("Width", RecipeStepSchemaBuilders.Number().Default(1).Description("The width of the widget, in columns.")),
            ("Height", RecipeStepSchemaBuilders.Number().Default(1).Description("The height of the widget, in rows.")),
        ]);
}
