using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Assessments.Deployments;

/// <summary>
/// Exports every grade scale.
/// </summary>
public sealed class LearningGradeScalesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<LearningGradeScalesDeploymentStep>("Learning");
    private static readonly LocalizationSource _title = LocalizationSource.Create<LearningGradeScalesDeploymentStep>("Learning grade scales");

    /// <inheritdoc />
    public static string Name => AssessmentsConstants.GradeScalesRecipeStep;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
