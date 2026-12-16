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

    /// <summary>
    /// Tells whether an agreement's entitlements are only its earlier hours written as an entitlement, as the
    /// entitlements step writes them, and nobody has changed them since: the one entitlement gives the same hours over
    /// the same period, with no rollover, top-up or purchase. Such an agreement reads the same either way; one whose
    /// entitlements were changed, or that was made with entitlements, reads its entitlements.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns><see langword="true"/> when its entitlements are its hours' copy.</returns>
    public static bool IsHoursCopy(Agreement agreement)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Entitlements is not [{ } entitlement] || FromHours(agreement.Hours) is not { } expected)
        {
            return false;
        }

        return entitlement.Kind == expected.Kind
            && entitlement.Amount == expected.Amount
            && entitlement.Period == expected.Period
            && (entitlement.Rollover?.Mode ?? RolloverMode.None) == RolloverMode.None
            && entitlement.TopUp is null
            && entitlement.Purchases is not { Count: > 0 };
    }
}
