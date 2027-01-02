using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Approvals.Recipes;

/// <summary>
/// Imports approval delegations, matched by id.
/// </summary>
internal sealed class ApprovalDelegationsRecipeStep : CatalogRecipeStep<ApprovalDelegation>
{
    /// <summary>
    /// The property that holds the delegations.
    /// </summary>
    public const string EntriesName = "Delegations";

    public ApprovalDelegationsRecipeStep(ICatalogManager<ApprovalDelegation> manager)
        : base(ApprovalsConstants.DelegationsRecipeStepName, EntriesName, manager)
    {
    }
}

/// <summary>
/// Describes the approval delegations recipe step.
/// </summary>
internal sealed class ApprovalDelegationsRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => ApprovalsConstants.DelegationsRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        if (_cached is not null)
        {
            return ValueTask.FromResult(_cached);
        }

        var delegation = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The delegation's id; an existing one is updated.")),
                ("DelegatorUserId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The user id whose approvals are handed over.")),
                ("DelegatorName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Their user name, as shown.")),
                ("DelegateUserId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The user id who decides in their place.")),
                ("DelegateName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Their user name, as shown.")),
                ("StartsOn", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first day, yyyy-MM-dd.")),
                ("EndsOn", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The last day, yyyy-MM-dd; a year after the first at most.")),
                ("Types", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The approval types handed over; empty for every type.")),
                ("Note", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null)))
            .Required("DelegatorUserId", "DelegateUserId", "StartsOn", "EndsOn")
            .AdditionalProperties(true);

        _cached = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Hands approvers' approvals to delegates for some days.")
            .Properties(
                (ApprovalDelegationsRecipeStep.EntriesName, new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(delegation).Description("The delegations to create, or update by id.")))
            .Required("name", ApprovalDelegationsRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }
}
