using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.BankDebits.Deployments;

/// <summary>
/// Describes the Bank debit settings deployment step to CrestApps Recipes.
/// </summary>
internal sealed class BankDebitSettingsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => nameof(BankDebitSettingsDeploymentStep);

    /// <inheritdoc />
    protected override string DisplayText => "Bank debit settings";

    /// <inheritdoc />
    protected override string Description => "Exports the settings of bank debits as a 'BankDebitSettings' recipe step. No debit and no bank account is exported.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield break;
    }
}
