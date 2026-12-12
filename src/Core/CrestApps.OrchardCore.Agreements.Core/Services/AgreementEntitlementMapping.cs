using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Turns an agreement's earlier hours into the entitlement they are (plan M09 E; fixture interpretation M1): one Hours
/// entitlement of the hours in minutes, for the whole agreement for a block and each month for an allowance, with no
/// rollover and no purchases.
/// </summary>
public static class AgreementEntitlementMapping
{
    /// <summary>
    /// The id given to the entitlement read from earlier hours when nothing was written yet.
    /// </summary>
    public const string HoursEntitlementId = "hours";

    /// <summary>
    /// Gives the entitlement earlier hours are.
    /// </summary>
    /// <param name="hours">The hours.</param>
    /// <param name="id">The entitlement's id; <see langword="null"/> uses <see cref="HoursEntitlementId"/>.</param>
    /// <returns>The entitlement, or <see langword="null"/> when the hours cover nothing.</returns>
    public static AgreementEntitlement FromHours(AgreementHours hours, string id = null)
    {
        if (hours is null || hours.Kind == AgreementHoursKind.None)
        {
            return null;
        }

        return new AgreementEntitlement
        {
            Id = id ?? HoursEntitlementId,
            Kind = EntitlementKind.Hours,
            Amount = hours.Hours * 60,
            Period = hours.Kind == AgreementHoursKind.Block ? EntitlementPeriod.Term : EntitlementPeriod.Month,
            Rollover = new EntitlementRollover { Mode = RolloverMode.None },
            Purchases = [],
        };
    }
}