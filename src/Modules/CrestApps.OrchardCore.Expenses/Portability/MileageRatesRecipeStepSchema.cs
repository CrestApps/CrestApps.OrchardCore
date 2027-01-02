using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>The schema of the <c>MileageRates</c> recipe step.</summary>
internal sealed class MileageRatesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.MileageRates;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.MileageRates, ExpensesRecipeEntries.Entries(
                    "The mileage rates to create or update by id.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                    ("EffectiveFrom", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first day it applies, yyyy-MM-dd.")),
                    ("RatePerUnit", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The amount per unit of distance.")),
                    ("Unit", ExpensesRecipeEntries.String("The unit of distance, such as km or mi.")),
                    ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(3).MaxLength(3).Description("The currency of the rate.")))),
            ],
            [ExpensesRecipeEntries.MileageRates]);
}
