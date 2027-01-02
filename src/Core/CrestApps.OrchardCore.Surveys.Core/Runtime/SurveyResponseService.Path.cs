using CrestApps.OrchardCore.Surveys.Core.Logic;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Runtime;

// Chooses the screen a respondent goes to next, and drops the answers of the screens a branch skips.
public sealed partial class SurveyResponseService
{
    private (string Next, SurveyEnding Ending) NextScreen(SurveyDefinition definition, SurveyResponse response, SurveyLogicState state, string cacheKey)
    {
        var step = MoveOn(definition, response, state, cacheKey, response.CurrentPageId);

        // Only a branch names an ending here. Otherwise the completion chooses it once the response is scored, so an
        // ending (or a rule it reads) on the score sees this response's score.
        return (step.Next, step.Ending);
    }

    // Moves on from a screen as a page post forward does: a branch that holds on the last screen of a page, else the next
    // screen that shows. A branch drops the answers of the screens it skips, except the locked answers checked with
    // immediate feedback, and what was calculated from them is calculated again. That comes before the target page is
    // looked at: whether it shows depends on the answers that stay, not on one of a page that is skipped.
    private NextStep MoveOn(SurveyDefinition definition, SurveyResponse response, SurveyLogicState state, string cacheKey, string current)
    {
        var plan = response.Plan;
        var index = plan.PageOrder.IndexOf(current);

        if (SurveyPlanNavigator.IsLastScreenOfPage(plan, current))
        {
            var pageId = SurveyPlanNavigator.PageOf(plan, current);
            var page = definition.Pages?.FirstOrDefault(item => string.Equals(item.Id, pageId, StringComparison.Ordinal));

            foreach (var branch in page?.Branches ?? [])
            {
                if (branch is null || !_logic.Holds(definition, response, state, branch.Rule, branch.Formula, cacheKey))
                {
                    continue;
                }

                if (branch.TargetKind == BranchTargetKind.Ending)
                {
                    var ending = definition.Endings?.FirstOrDefault(item => string.Equals(item.Id, branch.TargetId, StringComparison.Ordinal));

                    if (ending is not null)
                    {
                        // It skips every page after this one: a respondent who went back can have left answers on them.
                        return new NextStep(null, ending, Skip(index + 1, plan.PageOrder.Count));
                    }

                    continue;
                }

                var targetIndex = plan.PageOrder.FindIndex(index + 1, screen => string.Equals(SurveyPlanNavigator.PageOf(plan, screen), branch.TargetId, StringComparison.Ordinal));

                if (targetIndex < 0)
                {
                    // A branch only goes forward; publishing refuses one that does not.
                    continue;
                }

                state = Skip(index + 1, targetIndex);

                return new NextStep(SurveyPlanNavigator.FirstShowing(plan, state, targetIndex), null, state);
            }
        }

        return new NextStep(SurveyPlanNavigator.FirstShowing(plan, state, index + 1), null, state);

        // Drops the answers of the screens from a position in the plan up to, not including, another, and gives the logic
        // state of the answers left.
        SurveyLogicState Skip(int from, int to)
        {
            if (to <= from)
            {
                return state;
            }

            for (var skipped = from; skipped < to; skipped++)
            {
                RemoveUnlocked(response, SurveyPlanNavigator.QuestionsOf(plan, plan.PageOrder[skipped]));
            }

            return Settle(definition, response, cacheKey);
        }
    }

    // The screen after a screen (null at the end), the ending a branch goes to, and the logic state of the answers left.
    private readonly record struct NextStep(string Next, SurveyEnding Ending, SurveyLogicState State);

    // Walks on from the screen the respondent is on to the end, choosing each next screen as a page post forward would with
    // the answers given so far: a branch whose rule holds on those answers is taken (and drops the answers of the screens
    // it skips, unless locked), a branch point left unanswered takes no branch, so the walk goes on to the next screen
    // that shows, and a branch to an ending ends it. Returns the screens the walk reached, in order.
    private List<string> UnreachedScreens(SurveyDefinition definition, SurveyResponse response, SurveyLogicState state, string cacheKey)
    {
        var unreached = new List<string>();
        var plan = response.Plan;

        if (plan?.PageOrder is not { Count: > 0 } || string.IsNullOrEmpty(response.CurrentPageId) || !plan.PageOrder.Contains(response.CurrentPageId))
        {
            return unreached;
        }

        var seen = new HashSet<string>(response.PagePath ?? [], StringComparer.Ordinal) { response.CurrentPageId };
        var screen = response.CurrentPageId;

        // A next screen is always further on in the plan, so the walk ends; the set stops it on a bad plan too.
        while (screen is not null)
        {
            var step = MoveOn(definition, response, state, cacheKey, screen);

            if (step.Next is null || !seen.Add(step.Next))
            {
                break;
            }

            unreached.Add(step.Next);
            state = step.State;
            screen = step.Next;
        }

        return unreached;
    }
}
