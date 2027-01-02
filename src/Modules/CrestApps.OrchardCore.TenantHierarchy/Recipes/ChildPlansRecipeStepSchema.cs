using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.TenantHierarchy.Recipes;

/// <summary>
/// The schema of the recipe step that sets the plans of child tenants.
/// </summary>
internal sealed class ChildPlansRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => TenantHierarchyConstants.Recipes.ChildPlans;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
    {
        var exception = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                (nameof(ChildTenantLimitException.Kind), Text("The kind of the limit it replaces.")),
                (nameof(ChildTenantLimitException.Limit), Number("The limit that applies until it ends.")),
                (nameof(ChildTenantLimitException.EndsOn), Text("The last day it applies, such as 2027-01-31.")),
                (nameof(ChildTenantLimitException.Reason), Text("Why it was granted.")),
                (nameof(ChildTenantLimitException.GrantedBy), Text("Who granted it.")))
            .Required(nameof(ChildTenantLimitException.Kind), nameof(ChildTenantLimitException.Limit), nameof(ChildTenantLimitException.EndsOn), nameof(ChildTenantLimitException.Reason));

        var plan = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object, SchemaValueType.Null)
            .Description("What the child tenant may use. Null takes the plan away.")
            .Properties(
                (nameof(ChildTenantPlan.PlanId), Text("The id of the plan in the module that sold it.")),
                (nameof(ChildTenantPlan.PlanVersionId), Text("The id of the version of the plan.")),
                (nameof(ChildTenantPlan.Name), Text("The name of the plan.")),
                (nameof(ChildTenantPlan.FeatureProfile), Text("The feature profile of the plan. The policy of the parent must allow it.")),
                (nameof(ChildTenantPlan.Limits), new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(Number("A limit.")).Description("The limits, by kind.")),
                (nameof(ChildTenantPlan.Exceptions), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(exception).Description("Limits that are higher for some time.")));

        var entry = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The plan of a child tenant. Name the child tenant by ChildEntryId, ChildSlug or both. It must exist; the step never creates one.")
            .Properties(
                ("ChildEntryId", Text("The registry entry id of the child tenant.")),
                ("ChildSlug", Text("The slug of the child tenant, used when its entry id isn't known on the site.")),
                ("Plan", plan))
            .Required("Plan")
            .AdditionalProperties(true);

        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Sets the plans of child tenants: their feature profiles and limits.")
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(TenantHierarchyConstants.Recipes.ChildPlans).Description($"Recipe step discriminator. Must be '{TenantHierarchyConstants.Recipes.ChildPlans}'.")),
                (ChildPlansStep.EntriesName, new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(entry).Description("The child tenants and their plans.")))
            .Required("name", ChildPlansStep.EntriesName)
            .AdditionalProperties(true)
            .Build();
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String, SchemaValueType.Null).Description(description);

    private static JsonSchemaBuilder Number(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description(description);
}
