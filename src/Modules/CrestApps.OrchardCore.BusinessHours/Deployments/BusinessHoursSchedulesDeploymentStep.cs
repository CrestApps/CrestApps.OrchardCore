using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.BusinessHours.Deployments;

/// <summary>
/// Exports every business hours schedule.
/// </summary>
public sealed class BusinessHoursSchedulesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<BusinessHoursSchedulesDeploymentStep>("Configuration");
    private static readonly LocalizationSource _title = LocalizationSource.Create<BusinessHoursSchedulesDeploymentStep>("Business hours schedules");

    /// <inheritdoc />
    public static string Name => BusinessHoursConstants.RecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
