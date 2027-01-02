using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>The schema of the <c>ExpenseReports</c> recipe step.</summary>
internal sealed class ExpenseReportsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.Reports;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.Reports, ExpensesRecipeEntries.Entries(
                    "The expense reports to create or update by id, with their items.",
                    ("Number", ExpensesRecipeEntries.String("The number, such as EXP-00042.")),
                    ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The title.")),
                    ("UserId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The user who spent the money.")),
                    ("UserName", ExpensesRecipeEntries.String("The user's name.")),
                    ("Status", new JsonSchemaBuilder().Enum("Draft", "Submitted", "Approved", "Rejected", "Reimbursed").Description("Where the report stands.")),
                    ("Currency", ExpensesRecipeEntries.String("The currency its items are converted to.")),
                    ("Items", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(true)).Description("The expenses: Id, Date, CategoryId, Description, Merchant, Quantity, Amount, Currency, ExchangeRate, ConvertedAmount, PaymentMethod, AccountId, AgreementId, ProjectId, Billable, Justification and Status.")))),
            ],
            [ExpensesRecipeEntries.Reports]);
}
