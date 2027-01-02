using CrestApps.OrchardCore.Core.Deployments;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Surveys.Deployments;

/// <summary>
/// A deployment step that exports every evaluation rule.
/// </summary>
public sealed class EvaluationRulesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<EvaluationRulesDeploymentStep>("Learning");
    private static readonly LocalizationSource _title = LocalizationSource.Create<EvaluationRulesDeploymentStep>("Training evaluation rules");

    /// <inheritdoc />
    public static string Name => LearningSurveysConstants.EvaluationRulesStep;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
