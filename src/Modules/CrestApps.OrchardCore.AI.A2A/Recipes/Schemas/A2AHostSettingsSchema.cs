using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.AI.A2A.Recipes.Schemas;

/// <summary>
/// Describes the <c>A2AHostSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
public sealed class A2AHostSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(A2AHostSettings);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The agent profiles the A2A host exposes. None are exposed until they are picked; a caller still sees and runs only the agents they may chat with.")
            .Properties(
                (nameof(A2AHostSettings.ExposeAllAgents), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Default(false)
                    .Description("Whether every agent profile, including the ones added later, is exposed. When true, Agents is ignored.")),
                (nameof(A2AHostSettings.Agents), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The technical names of the agent profiles exposed when ExposeAllAgents is false.")),
                (nameof(A2AHostSettings.KeyRoleName), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Description("The role a client that signs in with the settings key acts as. Leave it out for a visitor. The Administrator role and a role that holds the site owner permission are ignored.")))
            .AdditionalProperties(true);
}
