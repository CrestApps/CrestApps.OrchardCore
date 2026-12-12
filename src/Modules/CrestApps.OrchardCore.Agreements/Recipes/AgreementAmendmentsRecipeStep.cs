using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Agreements.Recipes;

/// <summary>
/// Creates or updates agreement amendments by id.
/// </summary>
internal sealed class AgreementAmendmentsRecipeStep : CatalogRecipeStep<AgreementAmendment>
{
    public const string RecipeStepName = "AgreementAmendments";

    public const string EntriesName = "AgreementAmendments";

    public AgreementAmendmentsRecipeStep(ICatalogManager<AgreementAmendment> manager)
        : base(RecipeStepName, EntriesName, manager)
    {
    }
}

/// <summary>
/// The JSON schema of the <c>AgreementAmendments</c> recipe step.
/// </summary>
internal sealed class AgreementAmendmentsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => AgreementAmendmentsRecipeStep.RecipeStepName;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (AgreementAmendmentsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The amendment id.")),
                            ("AgreementId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The agreement.")),
                            ("AgreementNumber", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The agreement's number.")),
                            ("Sequence", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("The amendment's number within the agreement.")),
                            ("EffectiveDate", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The day it takes effect.")),
                            ("Reason", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Why it was made.")),
                            ("Changes", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("What changed.")),
                            ("Before", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The terms before, as JSON.")),
                            ("After", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The terms after, as JSON.")))
                        .Required("AgreementId", "Reason")
                        .AdditionalProperties(true))
                    .Description("The agreement amendments to create or update by id.")),
            ],
            [AgreementAmendmentsRecipeStep.EntriesName]);
}