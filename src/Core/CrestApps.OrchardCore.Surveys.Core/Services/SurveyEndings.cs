using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Reads how the endings of a definition are reached.
/// </summary>
public static class SurveyEndings
{
    /// <summary>
    /// Gets whether an ending is chosen by its own condition after the last page. The default ending never is: it is what
    /// is left when no other one applies.
    /// </summary>
    /// <param name="ending">The ending.</param>
    /// <returns>Whether its condition can choose it.</returns>
    public static bool IsConditional(SurveyEnding ending)
        => ending is { IsDefault: false, Condition: { } condition } && condition.Mode != VisibilityMode.Always;

    /// <summary>
    /// Gets whether a page branch or a full quota ends the survey with an ending.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="ending">The ending.</param>
    /// <returns>Whether something goes to it.</returns>
    public static bool IsTarget(SurveyDefinition definition, SurveyEnding ending)
    {
        ArgumentNullException.ThrowIfNull(definition);

        return !string.IsNullOrEmpty(ending?.Id)
            && ((definition.Pages ?? []).Any(page => (page?.Branches ?? []).Any(branch => branch is not null && branch.TargetKind != BranchTargetKind.Page && string.Equals(branch.TargetId, ending.Id, StringComparison.Ordinal)))
                || (definition.Quotas ?? []).Any(quota => quota?.Action == QuotaAction.ScreenOut && string.Equals(quota.EndingId, ending.Id, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Gets whether any respondent can reach an ending.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="ending">The ending.</param>
    /// <returns>Whether the ending is the default one, has a condition or is the target of a branch or a quota.</returns>
    public static bool IsReachable(SurveyDefinition definition, SurveyEnding ending)
        => ending is null || ending.IsDefault || IsConditional(ending) || IsTarget(definition, ending);
}
