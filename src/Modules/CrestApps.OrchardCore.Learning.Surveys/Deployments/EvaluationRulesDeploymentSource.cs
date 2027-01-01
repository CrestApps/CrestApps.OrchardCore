using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Learning.Surveys.Recipes;

namespace CrestApps.OrchardCore.Learning.Surveys.Deployments;

/// <summary>
/// Exports every evaluation rule by name.
/// </summary>
internal sealed class EvaluationRulesDeploymentSource : CatalogDeploymentSource<EvaluationRulesDeploymentStep, EvaluationRule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRulesDeploymentSource"/> class.
    /// </summary>
    /// <param name="manager">The evaluation rules.</param>
    public EvaluationRulesDeploymentSource(ICatalogManager<EvaluationRule> manager)
        : base(EvaluationRulesStep.EntriesName, manager)
    {
    }

    /// <inheritdoc />
    protected override IEnumerable<EvaluationRule> Order(IEnumerable<EvaluationRule> entries)
        => entries.OrderBy(entry => entry.DisplayText, StringComparer.OrdinalIgnoreCase);
}
