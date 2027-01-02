using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>The schema of the <c>RmmAccountMappings</c> recipe step.</summary>
internal sealed class RmmAccountMappingsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => RmmConstants.RecipeSteps.AccountMappings;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (RmmRecipeEntries.Mappings, RmmRecipeEntries.Entries(
                    "The account mappings to create or update by id, or by connection and organization.",
                    ("ConnectionId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The connection.")),
                    ("ExternalOrganizationId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The organization's id in the tool.")),
                    ("ExternalOrganizationName", RmmRecipeEntries.String("The organization's name in the tool.")),
                    ("AccountId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The account.")),
                    ("DeskId", RmmRecipeEntries.String("The desk of the organization's alerts; empty for the connection's.")))),
            ],
            [RmmRecipeEntries.Mappings]);
}
