using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.TenantHierarchy.Recipes;

/// <summary>
/// Describes the <c>TenantHierarchyChildOwners</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class ChildOwnersRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => TenantHierarchyConstants.Recipes.ChildOwners;

    protected override JsonSchema CreateSchema()
    {
        var owner = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The record a child tenant belongs to. Name the child tenant by ChildEntryId, ChildSlug or both. It must exist; the step never creates one.")
            .Properties(
                ("ChildEntryId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The registry entry id of the child tenant.")),
                ("ChildSlug", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The slug of the child tenant, used when its entry id isn't known on the site.")),
                ("Owner", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The record, written as Kind:Id, such as Content: and a content item id. An empty string takes the owner away.")))
            .Required("Owner")
            .AdditionalProperties(true);

        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Sets the records child tenants belong to.")
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(TenantHierarchyConstants.Recipes.ChildOwners).Description($"Recipe step discriminator. Must be '{TenantHierarchyConstants.Recipes.ChildOwners}'.")),
                (ChildOwnersStep.EntriesName, new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(owner).Description("The child tenants and their owners.")))
            .Required("name", ChildOwnersStep.EntriesName)
            .AdditionalProperties(true)
            .Build();
    }
}
