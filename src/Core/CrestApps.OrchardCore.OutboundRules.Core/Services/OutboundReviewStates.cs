using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Says whether a rule's review counts.
/// </summary>
public static class OutboundReviewStates
{
    /// <summary>
    /// Returns the review that counts on a day: the site's own when it is about the rule as it is now, or the data's.
    /// </summary>
    /// <param name="definition">The rule.</param>
    /// <param name="site">What the site confirmed, or <see langword="null"/>.</param>
    /// <param name="day">The day.</param>
    /// <returns>The state and the last day the review counts.</returns>
    public static (OutboundReviewStatus Status, DateOnly ReviewDue) Get(OutboundRuleDefinition definition, SiteRulesFact site, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(definition);

        return Get(definition.Id, definition.Hash, definition.Review, site, day);
    }

    /// <summary>
    /// Returns the review that counts on a day of the finding that a place has no rules of its own.
    /// </summary>
    /// <param name="jurisdiction">The place.</param>
    /// <param name="site">What the site confirmed, or <see langword="null"/>.</param>
    /// <param name="day">The day.</param>
    /// <returns>The state and the last day the review counts.</returns>
    public static (OutboundReviewStatus Status, DateOnly ReviewDue) Get(OutboundJurisdiction jurisdiction, SiteRulesFact site, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(jurisdiction);

        return Get(GetId(jurisdiction), jurisdiction.Hash, jurisdiction.Review ?? new OutboundRuleReview(), site, day);
    }

    /// <summary>
    /// Returns the id under which a place without rules of its own is confirmed.
    /// </summary>
    /// <param name="jurisdiction">The place.</param>
    public static string GetId(OutboundJurisdiction jurisdiction)
    {
        ArgumentNullException.ThrowIfNull(jurisdiction);

        return $"place:{jurisdiction.Code}";
    }

    private static (OutboundReviewStatus Status, DateOnly ReviewDue) Get(
        string id,
        string hash,
        OutboundRuleReview review,
        SiteRulesFact site,
        DateOnly day)
    {
        var confirmation = site?.Confirmations.FirstOrDefault(item =>
            string.Equals(item.RuleId, id, StringComparison.Ordinal) &&
            string.Equals(item.RuleHash, hash, StringComparison.Ordinal));

        var status = confirmation is null ? review.Status : OutboundReviewStatus.Reviewed;
        var due = confirmation?.ReviewDue ?? review.ReviewDue;

        return day > due ? (OutboundReviewStatus.Expired, due) : (status, due);
    }
}
