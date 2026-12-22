using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// The overage rates an agreement was given after its periods closed without one. A rate goes for the periods that start on
/// the day its amendment takes effect or later; the ones before stay without, until an amendment takes effect earlier. Pure.
/// </summary>
internal static class AgreementOverageRates
{
    /// <summary>
    /// Gives the rate in effect for a period that closed without one.
    /// </summary>
    /// <param name="amendments">The amendments of the agreement, in any order.</param>
    /// <param name="entitlementId">The hours.</param>
    /// <param name="start">The period's first day.</param>
    /// <returns>The rate, zero when they are free, or <see langword="null"/> when they have none.</returns>
    public static decimal? RateOn(IEnumerable<AgreementAmendment> amendments, string entitlementId, DateOnly start)
    {
        decimal? rate = null;

        foreach (var amendment in (amendments ?? []).Where(amendment => amendment.EffectiveDate <= start).OrderBy(amendment => amendment.Sequence))
        {
            var after = RateOf(amendment.After, entitlementId);

            // One that changes nothing says from when the terms go as they are.
            if (after != RateOf(amendment.Before, entitlementId) || string.Equals(amendment.Before, amendment.After, StringComparison.Ordinal))
            {
                rate = after;
            }
        }

        return rate;
    }

    private static decimal? RateOf(string terms, string entitlementId)
        => string.IsNullOrEmpty(terms) || JsonNode.Parse(terms)?[nameof(Agreement.Entitlements)] is not JsonArray entitlements
            ? null
            : entitlements
                .OfType<JsonObject>()
                .FirstOrDefault(entitlement => string.Equals(entitlement[nameof(AgreementEntitlement.Id)]?.GetValue<string>(), entitlementId, StringComparison.Ordinal))
                ?[nameof(AgreementEntitlement.OverageRate)]?.GetValue<decimal>();
}
