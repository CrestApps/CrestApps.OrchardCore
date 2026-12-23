using System.Text.Json;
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
            && entitlement.From is null
            && entitlement.Purchases is not { Count: > 0 };
    }

    /// <summary>
    /// Tells whether an agreement covers hours, whether by its earlier hours or by its entitlements.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>Whether it does.</returns>
    public static bool CoversHours(Agreement agreement)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        return AgreementBalanceService.EntitlementsOf(agreement).Any(entitlement => entitlement.Kind == EntitlementKind.Hours);
    }

    /// <summary>
    /// Keeps one source of an agreement's hours when it changes: a change of the earlier hours changes the entitlement
    /// that is their copy, and an agreement whose entitlements say more than its hours, or that lost its last one, has no
    /// earlier hours any more. Doing it twice changes nothing more.
    /// </summary>
    /// <param name="agreement">The agreement, changed.</param>
    /// <param name="stored">The agreement as it is stored; <see langword="null"/> for a new one.</param>
    /// <returns><see langword="false"/> when only the earlier hours were changed though the entitlements say what the
    /// agreement covers, so the change would do nothing.</returns>
    public static bool KeepOneSource(Agreement agreement, Agreement stored)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        agreement.Hours ??= new AgreementHours();
        agreement.Entitlements ??= [];

        var hoursChanged = stored is not null && !SameHours(agreement.Hours, stored.Hours);

        if (agreement.Entitlements.Count == 0)
        {
            if (stored?.Entitlements is { Count: > 0 } && !hoursChanged)
            {
                ClearHours(agreement);
            }

            return true;
        }

        if (agreement.Hours.Kind == AgreementHoursKind.None && !hoursChanged || IsHoursCopy(agreement))
        {
            return true;
        }

        var entitlementsChanged = stored is null || !SameLines(agreement.Entitlements, stored.Entitlements);

        if (hoursChanged && !entitlementsChanged)
        {
            if (!IsHoursCopy(stored))
            {
                return agreement.Hours.Kind == AgreementHoursKind.None;
            }

            if (FromHours(agreement.Hours, agreement.Entitlements[0].Id) is not { } copy)
            {
                agreement.Entitlements = [];

                return true;
            }

            agreement.Entitlements[0].Amount = copy.Amount;
            agreement.Entitlements[0].Period = copy.Period;

            return true;
        }

        ClearHours(agreement);

        return true;
    }

    private static void ClearHours(Agreement agreement)
        => agreement.Hours = new AgreementHours { RoundingMinutes = agreement.Hours.RoundingMinutes };

    private static bool SameHours(AgreementHours first, AgreementHours second)
        => (first?.Kind ?? AgreementHoursKind.None) == (second?.Kind ?? AgreementHoursKind.None)
            && (first is null || first.Kind == AgreementHoursKind.None || first.Hours == second.Hours);

    private static bool SameLines(List<AgreementEntitlement> first, List<AgreementEntitlement> second)
        => string.Equals(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second ?? []), StringComparison.Ordinal);
}
