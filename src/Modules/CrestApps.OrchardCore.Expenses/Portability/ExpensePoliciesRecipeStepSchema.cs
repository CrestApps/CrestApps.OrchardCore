using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>The schema of the <c>ExpensePolicies</c> recipe step.</summary>
internal sealed class ExpensePoliciesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.Policies;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.Policies, ExpensesRecipeEntries.Entries(
                    "The expense policies to create or update by id.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                    ("Description", ExpensesRecipeEntries.String("What the policy is for.")),
                    ("CategoryId", ExpensesRecipeEntries.String("The category it applies to; empty for every category.")),
                    ("RoleNames", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The roles it applies to; empty for everyone.")),
                    ("LimitPerItem", ExpensesRecipeEntries.Number("The most one expense may be, in the base currency.")),
                    ("LimitPerDay", ExpensesRecipeEntries.Number("The most a day's expenses of the category may come to.")),
                    ("ReceiptRequiredAbove", ExpensesRecipeEntries.Number("The amount above which a receipt is needed.")),
                    ("AllowedCurrencies", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The currencies allowed; empty for any.")),
                    ("Enabled", ExpensesRecipeEntries.Boolean("Whether the policy applies.")))),
            ],
            [ExpensesRecipeEntries.Policies]);
}
