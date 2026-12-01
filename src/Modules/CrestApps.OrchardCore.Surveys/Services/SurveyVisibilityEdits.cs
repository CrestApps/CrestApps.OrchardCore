using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// Builds the visibility of an item whose editor sets its rule only (a choice, an ending), keeping what the editor
/// doesn't show: the "hide when" mode and the formula a recipe or an import gave it.
/// </summary>
internal static class SurveyVisibilityEdits
{
    /// <summary>
    /// Builds the visibility from the posted rule and the visibility the item had.
    /// </summary>
    /// <param name="kept">The visibility the item had, or <see langword="null"/> for a new item.</param>
    /// <param name="rule">The posted rule, or <see langword="null"/> for none.</param>
    /// <returns>The visibility: always shown when there is neither a rule nor a formula.</returns>
    public static SurveyVisibility WithRule(SurveyVisibility kept, ConditionRule rule)
    {
        var formula = string.IsNullOrWhiteSpace(kept?.Formula) ? null : kept.Formula;

        if (rule is null && formula is null)
        {
            return new SurveyVisibility();
        }

        return new SurveyVisibility
        {
            Mode = kept?.Mode == VisibilityMode.HideWhen ? VisibilityMode.HideWhen : VisibilityMode.ShowWhen,
            Rule = rule,
            Formula = formula,
        };
    }
}
