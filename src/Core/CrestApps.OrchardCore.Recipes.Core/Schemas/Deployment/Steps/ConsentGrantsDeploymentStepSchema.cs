using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the schema of the <c>ConsentGrantsDeploymentStep</c> of the Consent Records feature.
/// </summary>
public sealed class ConsentGrantsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "ConsentGrantsDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Consents";

    /// <inheritdoc />
    protected override string Description => "Exports every consent people gave to be called, texted or e-mailed, with its wording, as a 'ConsentGrants' recipe step. They hold e-mail addresses and phone numbers, which are personal data.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield break;
    }
}
