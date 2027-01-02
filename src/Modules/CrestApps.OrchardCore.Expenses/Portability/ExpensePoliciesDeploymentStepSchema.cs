using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

internal sealed class ExpensePoliciesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ExpensePoliciesDeploymentStep);

    protected override string DisplayText => "Expense policies";

    protected override string Description => "Exports every expense policy.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
