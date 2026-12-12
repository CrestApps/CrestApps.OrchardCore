using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// An agreement with the coverage rules it is read with.
/// </summary>
/// <param name="Agreement">The agreement.</param>
/// <param name="Rules">Its rules.</param>
public sealed record CoverageCandidate(Agreement Agreement, IReadOnlyList<CoverageRule> Rules);

/// <summary>
/// Decides which agreement covers work (plan M09 D rules 2, 3 and 9): among the account's agreements in force on the
/// work date with a matching include rule, non-umbrella agreements first, then the most specific matching include rule,
/// the earliest start, the account's default and the lowest number; the first one no exclude rule matches wins. Pure.
/// </summary>
public static class AgreementCoverageEngine
{
    /// <summary>
    /// The subject filter kind Agreements gives itself: the record kind of the work's subject.
    /// </summary>
    public const string RecordKindFilter = CoverageSubjectKinds.RecordKind;

    /// <summary>
    /// Decides which agreement covers the work.
    /// </summary>
    /// <param name="request">The work.</param>
    /// <param name="candidates">The account's agreements with their rules.</param>
    /// <param name="accountDefaultAgreementId">The account's default agreement, if any.</param>
    /// <param name="insideWindow">Whether the work starts inside each schedule's open hours, by schedule; a schedule
    /// missing or <see langword="null"/> matches neither inside nor outside.</param>
    /// <param name="ignoreCase">Whether a subject filter kind compares without case.</param>
    /// <returns>The decision.</returns>
    public static CoverageDecision Decide(
        CoverageRequest request,
        IReadOnlyList<CoverageCandidate> candidates,
        string accountDefaultAgreementId,
        IReadOnlyDictionary<string, bool?> insideWindow,
        Func<string, bool> ignoreCase)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrEmpty(request.AccountId))
        {
            return new CoverageDecision { Error = CoverageReasons.AccountRequired };
        }

        if (request.WorkDate is not { } workDate)
        {
            return new CoverageDecision { Error = CoverageReasons.WorkDateRequired };
        }

        var inForce = (candidates ?? [])
            .Where(candidate => string.Equals(candidate.Agreement.AccountId, request.AccountId, StringComparison.Ordinal)
                && candidate.Agreement.Status == AgreementStatus.Active
                && candidate.Agreement.StartDate <= workDate
                && (candidate.Agreement.EndDate is null || workDate <= candidate.Agreement.EndDate))
            .ToList();

        if (inForce.Count == 0)
        {
            return new CoverageDecision { Reason = CoverageReasons.NoAgreementInForce };
        }

        var ranked = new List<Ranked>();

        foreach (var candidate in inForce)
        {
            var rules = candidate.Rules ?? [];
            var includes = rules.Where(rule => rule.Include && Matches(rule, request, insideWindow, ignoreCase)).ToList();

            if (includes.Count == 0)
            {
                continue;
            }

            var specificity = includes.Max(Specificity);
            var best = includes.First(rule => Specificity(rule) == specificity);

            ranked.Add(new Ranked(
                candidate.Agreement,
                string.Equals(candidate.Agreement.Kind, AgreementKinds.Umbrella, StringComparison.Ordinal),
                specificity,
                string.Equals(candidate.Agreement.ItemId, accountDefaultAgreementId, StringComparison.Ordinal),
                rules.Any(rule => !rule.Include && Matches(rule, request, insideWindow, ignoreCase)),
                best.RateCardId));
        }

        if (ranked.Count == 0)
        {
            return new CoverageDecision { Reason = CoverageReasons.NotCovered };
        }

        ranked.Sort(Compare);

        var winnerIndex = ranked.FindIndex(candidate => !candidate.Excluded);

        if (winnerIndex < 0)
        {
            return new CoverageDecision { Reason = CoverageReasons.ExcludedByPrefix + ranked[0].Agreement.ItemId };
        }

        var winner = ranked[winnerIndex];
        string reason;

        if (winnerIndex > 0)
        {
            reason = CoverageReasons.ExcludedByPrefix + ranked[0].Agreement.ItemId;
        }
        else if (ranked.Skip(winnerIndex + 1).FirstOrDefault(candidate => !candidate.Excluded) is not { } runnerUp)
        {
            reason = CoverageReasons.OnlyMatch;
        }
        else if (winner.Umbrella != runnerUp.Umbrella)
        {
            reason = CoverageReasons.NonUmbrellaFirst;
        }
        else if (winner.Specificity != runnerUp.Specificity)
        {
            reason = CoverageReasons.MostSpecific;
        }
        else if (winner.Agreement.StartDate != runnerUp.Agreement.StartDate)
        {
            reason = CoverageReasons.EarliestStart;
        }
        else if (winner.IsDefault != runnerUp.IsDefault)
        {
            reason = CoverageReasons.AccountDefault;
        }
        else
        {
            reason = CoverageReasons.LowestNumber;
        }

        return new CoverageDecision
        {
            AgreementId = winner.Agreement.ItemId,
            EntitlementId = EntitlementOf(winner.Agreement),
            RateCardId = string.IsNullOrEmpty(winner.RateCardId) ? null : winner.RateCardId,
            Reason = reason,
        };
    }

    /// <summary>
    /// Gives a rule's specificity: how many kinds of criteria it names (work roles, stages, sites, a time window and
    /// each subject filter kind), whatever the number of values.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The specificity.</returns>
    public static int Specificity(CoverageRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return (rule.WorkRoleIds is { Count: > 0 } ? 1 : 0)
            + (rule.TimeStageIds is { Count: > 0 } ? 1 : 0)
            + (rule.SiteIds is { Count: > 0 } ? 1 : 0)
            + (string.IsNullOrEmpty(rule.TimeWindow?.HoursScheduleId) ? 0 : 1)
            + (rule.SubjectFilters ?? []).Where(filter => filter.Values is { Count: > 0 }).Select(filter => filter.Kind).Distinct(StringComparer.OrdinalIgnoreCase).Count();
    }

    /// <summary>
    /// Gives the entitlement covered work draws: the agreement's first unlimited one, else its first hours, money or
    /// incidents one.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The entitlement's id, or <see langword="null"/>.</returns>
    public static string EntitlementOf(Agreement agreement)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        foreach (var kind in (EntitlementKind[])[EntitlementKind.Unlimited, EntitlementKind.Hours, EntitlementKind.Money, EntitlementKind.Incidents])
        {
            if ((agreement.Entitlements ?? []).FirstOrDefault(entitlement => entitlement.Kind == kind) is { } found)
            {
                return found.Id;
            }
        }

        return null;
    }

    private static bool Matches(CoverageRule rule, CoverageRequest request, IReadOnlyDictionary<string, bool?> insideWindow, Func<string, bool> ignoreCase)
    {
        if (!InList(rule.WorkRoleIds, request.WorkRoleId, StringComparer.Ordinal)
            || !InList(rule.TimeStageIds, request.TimeStageId, StringComparer.Ordinal)
            || !InList(rule.SiteIds, request.SiteId, StringComparer.Ordinal))
        {
            return false;
        }

        foreach (var filter in rule.SubjectFilters ?? [])
        {
            if (filter.Values is not { Count: > 0 })
            {
                continue;
            }

            var value = string.Equals(filter.Kind, RecordKindFilter, StringComparison.OrdinalIgnoreCase)
                ? request.Subject.Kind
                : request.SubjectValues?.TryGetValue(filter.Kind ?? string.Empty, out var found) == true ? found : null;
            var comparer = ignoreCase?.Invoke(filter.Kind) == true ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

            if (!InList(filter.Values, value, comparer))
            {
                return false;
            }
        }

        if (rule.TimeWindow is { HoursScheduleId: { Length: > 0 } scheduleId } window)
        {
            if (insideWindow is null || !insideWindow.TryGetValue(scheduleId, out var inside) || inside is null || inside.Value != window.Inside)
            {
                return false;
            }
        }

        return true;
    }

    // An empty list names nothing; a list naming values needs the request's value among them.
    private static bool InList(List<string> values, string value, StringComparer comparer)
        => values is not { Count: > 0 } || (!string.IsNullOrEmpty(value) && values.Contains(value, comparer));

    private static int Compare(Ranked first, Ranked second)
    {
        var result = first.Umbrella.CompareTo(second.Umbrella);

        if (result == 0)
        {
            result = second.Specificity.CompareTo(first.Specificity);
        }

        if (result == 0)
        {
            result = first.Agreement.StartDate.CompareTo(second.Agreement.StartDate);
        }

        if (result == 0)
        {
            result = second.IsDefault.CompareTo(first.IsDefault);
        }

        if (result == 0)
        {
            result = string.CompareOrdinal(first.Agreement.Number, second.Agreement.Number);
        }

        return result;
    }

    private sealed record Ranked(Agreement Agreement, bool Umbrella, int Specificity, bool IsDefault, bool Excluded, string RateCardId);
}
