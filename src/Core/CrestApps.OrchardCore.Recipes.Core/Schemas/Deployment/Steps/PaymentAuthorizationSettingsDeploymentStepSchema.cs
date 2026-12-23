using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Schema for the "PaymentAuthorizationSettingsDeploymentStep" deployment step.
/// </summary>
public sealed class PaymentAuthorizationSettingsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string StepType => "PaymentAuthorizationSettingsDeploymentStep";

    /// <inheritdoc/>
    protected override string DisplayText => "Payment authorization settings";

    /// <inheritdoc/>
    protected override string Description => "Exports the texts payers sign and the settings of Payment Authorizations, as a 'PaymentAuthorizationSettings' recipe step. No authorization is exported.";

    /// <inheritdoc/>
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield break;
    }
}
