using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The overage rate of a period: the one in effect on its first day. A rate that is entered, changed or taken away goes for
/// the periods that start on the day its amendment takes effect or later, so the running one keeps what it had, unless the
/// amendment takes effect on its first day or before. Pure.
/// </summary>
public static class AgreementOverageRates
{
    /// <summary>
    /// Gives the rate in effect on a day.
    /// </summary>
    /// <param name="amendments">The amendments of the agreement, in any order.</param>
    /// <param name="entitlementId">The hours.</param>
    /// <param name="day">The day, such as a period's first.</param>
    /// <param name="otherwise">The rate when no amendment tells.</param>
    /// <returns>The rate, zero when the hours are free, or <see langword="null"/> when they have none.</returns>
    public static decimal? RateOn(IEnumerable<AgreementAmendment> amendments, string entitlementId, DateOnly day, decimal? otherwise)
    {
        var rate = otherwise;
        var isChanged = false;

        // One that doesn't keep the terms tells nothing.
        foreach (var amendment in (amendments ?? []).Where(amendment => !string.IsNullOrEmpty(amendment.Before) && !string.IsNullOrEmpty(amendment.After)).OrderBy(amendment => amendment.Sequence))
        {
            var (had, before) = RateOf(amendment.Before, entitlementId);
            var (has, after) = RateOf(amendment.After, entitlementId);
            var changes = before != after;

            if (!isChanged && (changes || !had && has))
            {
                // What it was until its first change. Hours that are new have the rate they came with from their first day.
                rate = had ? before : after;
                isChanged = true;
            }

            // One that changes nothing says from when the terms go as they are.
            if (amendment.EffectiveDate <= day && (changes || string.Equals(amendment.Before, amendment.After, StringComparison.Ordinal)))
            {
                rate = after;
            }
        }

        return rate;
    }

    private static (bool Has, decimal? Rate) RateOf(string terms, string entitlementId)
        => (JsonNode.Parse(terms)?[nameof(Agreement.Entitlements)] as JsonArray)?
            .OfType<JsonObject>()
            .FirstOrDefault(entitlement => string.Equals(entitlement[nameof(AgreementEntitlement.Id)]?.GetValue<string>(), entitlementId, StringComparison.Ordinal)) is { } found
            ? (true, found[nameof(AgreementEntitlement.OverageRate)]?.GetValue<decimal>())
            : (false, null);
}
