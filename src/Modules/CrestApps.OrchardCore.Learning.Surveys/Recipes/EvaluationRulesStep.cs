using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Learning.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Surveys.Recipes;

/// <summary>
/// Creates or updates evaluation rules from a recipe, matched by <c>ItemId</c>.
/// </summary>
internal sealed class EvaluationRulesStep : CatalogRecipeStep<EvaluationRule>
{
    /// <summary>
    /// The name of the step's list of rules.
    /// </summary>
    public const string EntriesName = "Rules";

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRulesStep"/> class.
    /// </summary>
    /// <param name="manager">The evaluation rules.</param>
    public EvaluationRulesStep(ICatalogManager<EvaluationRule> manager)
        : base(LearningSurveysConstants.EvaluationRulesStep, EntriesName, manager)
    {
    }
}
