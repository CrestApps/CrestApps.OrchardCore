using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Surveys.Services;

/// <summary>
/// Adds the evaluation rules under the Learning menu.
/// </summary>
internal sealed class EvaluationRulesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRulesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public EvaluationRulesAdminMenu(IStringLocalizer<EvaluationRulesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Orchard merges items with the same caption into the first one it meets, so the Learning item is named as
        // Learning's own menu names it; otherwise its icon could be lost.
        builder.Add(S["Learning"], "after", learning => learning
            .Id("learning")
            .AddClass("learning")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-graduation-cap")
            .Add(S["Training evaluation"], S["Training evaluation"].PrefixPosition(), rules => rules
                .Id("learningEvaluations")
                .Action("Index", "EvaluationRules", LearningSurveysConstants.Feature)
                .Permission(LearningSurveysPermissions.ManageTrainingEvaluations)
                .LocalNav()), priority: 1);

        return ValueTask.CompletedTask;
    }
}
