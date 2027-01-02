using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

internal sealed class ExpenseReportsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ExpenseReportsDeploymentStep);

    protected override string DisplayText => "Expense reports";

    protected override string Description => "Exports every expense report with its items.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
