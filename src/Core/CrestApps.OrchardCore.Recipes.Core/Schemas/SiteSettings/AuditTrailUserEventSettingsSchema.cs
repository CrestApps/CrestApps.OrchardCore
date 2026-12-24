using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the user event settings of the audit trail.
/// </summary>
public sealed class AuditTrailUserEventSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "AuditTrailUserEventSettings";

    /// <summary>
    /// Builds the schema for the user event settings of the audit trail.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("UserSnapshotRedactors", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).AdditionalProperties(RecipeStepSchemaBuilders.String()).Description("The redactors of the recorded properties: an object of property names of the user to the names of registered redactors, for example 'NullRedactor' to record the value as it is or 'ErasingRedactor' to erase it. A property that isn't listed is not recorded.")),
                ],
                additionalProperties: false)
            .Description("Controls which user properties the audit trail records in the snapshots of users.");
}
