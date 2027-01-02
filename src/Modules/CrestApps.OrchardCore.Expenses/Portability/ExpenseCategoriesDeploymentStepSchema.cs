using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

internal sealed class ExpenseCategoriesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ExpenseCategoriesDeploymentStep);

    protected override string DisplayText => "Expense categories";

    protected override string Description => "Exports every expense category.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
