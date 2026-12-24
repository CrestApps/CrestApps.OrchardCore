using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.MailingLists.Deployments;

/// <summary>
/// Exports every mailing list, without its members.
/// </summary>
public sealed class MailingListsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MailingListsDeploymentStep>("Mailing lists");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MailingListsDeploymentStep>("Mailing lists");

    /// <inheritdoc/>
    public static string Name => Recipes.MailingListsRecipeStep.RecipeName;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
