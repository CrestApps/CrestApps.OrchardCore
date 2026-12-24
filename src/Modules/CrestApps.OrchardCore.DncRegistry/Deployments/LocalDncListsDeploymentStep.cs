using CrestApps.OrchardCore.DncRegistry.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.DncRegistry.Deployments;

/// <summary>
/// Exports every imported local do-not-call list, with its phone numbers, as a <c>LocalDncLists</c> recipe step. Phone numbers are personal data: add the step to a plan only to move them to a site you trust.
/// </summary>
public sealed class LocalDncListsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<LocalDncListsDeploymentStep>("Do not call");
    private static readonly LocalizationSource _title = LocalizationSource.Create<LocalDncListsDeploymentStep>("Local DNC lists");

    /// <inheritdoc/>
    public static string Name => LocalDncListsStep.StepKey;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
