using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Rates.Recipes;

/// <summary>
/// Creates or updates work roles, matched by <c>ItemId</c>, else by <c>Code</c>, so a recipe written by hand updates
/// the role it names instead of adding a second one with its code.
/// </summary>
internal sealed class WorkRolesRecipeStep : CatalogRecipeStep<WorkRole>
{
    public const string EntriesName = "WorkRoles";

    private readonly IWorkRoleManager _manager;

    public WorkRolesRecipeStep(IWorkRoleManager manager)
        : base(RatesConstants.RecipeSteps.WorkRoles, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<WorkRole> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await _manager.FindByIdAsync(id) is { } role)
        {
            return role;
        }

        return data[nameof(WorkRole.Code)] is JsonValue value && value.TryGetValue<string>(out var code)
            ? await _manager.FindByCodeAsync(code)
            : null;
    }
}

/// <summary>
/// The schema of the <c>WorkRoles</c> recipe step.
/// </summary>
internal sealed class WorkRolesRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => RatesConstants.RecipeSteps.WorkRoles;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (WorkRolesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The work role id; omit it to match by code or create one.")),
                            ("Code", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).MaxLength(50).Description("The short code, unique among work roles, such as TECH.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What people in the role do.")),
                            ("Active", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the role can be chosen for new work and cards.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the role, by name.")))
                        .Required("Code", "Name")
                        .AdditionalProperties(true))
                    .Description("The work roles to create or update by id or code.")),
            ],
            [WorkRolesRecipeStep.EntriesName]);
}
