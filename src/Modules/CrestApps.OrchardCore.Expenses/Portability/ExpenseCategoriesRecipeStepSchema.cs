using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>The schema of the <c>ExpenseCategories</c> recipe step.</summary>
internal sealed class ExpenseCategoriesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.Categories;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.Categories, ExpensesRecipeEntries.Entries(
                    "The expense categories to create or update by id or name.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name, such as Travel.")),
                    ("Description", ExpensesRecipeEntries.String("What the category is for.")),
                    ("Kind", new JsonSchemaBuilder().Enum("Standard", "Mileage", "PerDiem").Description("Standard (an amount), Mileage (a distance at the mileage rate) or PerDiem (days at the daily allowance).")),
                    ("GlCode", ExpensesRecipeEntries.String("The ledger account the category posts to.")),
                    ("TaxCategoryCode", ExpensesRecipeEntries.String("The tax category, for tax reporting.")),
                    ("BillableByDefault", ExpensesRecipeEntries.Boolean("Whether new expenses of the category are billable.")),
                    ("ReceiptRequiredAbove", ExpensesRecipeEntries.Number("The amount above which a receipt is needed.")),
                    ("DailyAllowance", ExpensesRecipeEntries.Number("The amount per day of a per diem category.")),
                    ("MarkupPercent", ExpensesRecipeEntries.Number("The percent added to the cost when the expense is billed to a customer.")),
                    ("Enabled", ExpensesRecipeEntries.Boolean("Whether people can choose it.")))),
            ],
            [ExpensesRecipeEntries.Categories]);
}
