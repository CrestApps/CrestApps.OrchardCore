using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>The schema of the <c>RmmConnections</c> recipe step.</summary>
internal sealed class RmmConnectionsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => RmmConstants.RecipeSteps.Connections;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (RmmRecipeEntries.Connections, RmmRecipeEntries.Entries(
                    "The RMM connections to create or update by id or name. Credentials stay in the data connection.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                    ("Provider", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The provider's technical name, such as NinjaOne.")),
                    ("DataConnectionId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The HTTP API data connection with the tool's address, credentials and WebhookSecret.")),
                    ("Enabled", RmmRecipeEntries.Boolean("Whether it syncs devices and takes webhooks.")),
                    ("DeskId", RmmRecipeEntries.String("The desk of alerts from mapped organizations.")),
                    ("TriageDeskId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The desk of alerts nobody mapped.")),
                    ("AutoResolve", RmmRecipeEntries.Boolean("Whether a ticket is solved when its alert clears.")),
                    ("AssetTypeId", RmmRecipeEntries.String("The asset type of new devices; empty to create no assets.")))),
            ],
            [RmmRecipeEntries.Connections]);
}
