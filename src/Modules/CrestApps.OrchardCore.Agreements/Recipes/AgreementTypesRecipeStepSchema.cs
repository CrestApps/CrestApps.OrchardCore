using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Agreements.Recipes;

/// <summary>
/// The JSON schema of the <c>AgreementTypes</c> recipe step.
/// </summary>
internal sealed class AgreementTypesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => AgreementTypesRecipeStep.RecipeStepName;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (AgreementTypesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The type id; omit it to create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A description for the people who pick it.")),
                            ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The agreement kind, such as RecurringService, BlockHours, Retainer, PerIncident, TimeAndMaterials, FixedPrice or Umbrella.")),
                            ("TermMonths", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Maximum(120).Description("How many months an agreement made from it runs; empty until cancelled.")),
                            ("RoundingMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Enum(0, 6, 15, 30).Description("What each entry of time is rounded up to, in minutes.")),
                            ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The currency of its amounts.")),
                            ("Entitlements", AgreementsRecipeSchemas.Entitlements()),
                            ("CoverageRules", AgreementsRecipeSchemas.CoverageRules()),
                            ("Additions", AgreementsRecipeSchemas.Additions()),
                            ("RenewalPolicy", AgreementsRecipeSchemas.RenewalPolicy()),
                            ("Enabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether it is offered.")))
                        .Required("Name", "Kind")
                        .AdditionalProperties(true))
                    .Description("The agreement types to create or update by id.")),
            ],
            [AgreementTypesRecipeStep.EntriesName]);
}