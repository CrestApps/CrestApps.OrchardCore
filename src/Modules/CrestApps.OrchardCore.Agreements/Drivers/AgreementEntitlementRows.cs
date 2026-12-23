using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.ViewModels;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// Turns entitlements into the editor's rows and back, for agreements and agreement types alike. Hours are edited in
/// hours and kept in minutes.
/// </summary>
internal static class AgreementEntitlementRows
{
    public static EntitlementRowViewModel ToRow(AgreementEntitlement entitlement)
    {
        var scale = ScaleOf(entitlement.Kind);

        return new EntitlementRowViewModel
        {
            Id = entitlement.Id,
            Name = entitlement.Name,
            Kind = entitlement.Kind,
            Amount = entitlement.Amount / scale,
            Period = entitlement.Period,
            From = entitlement.From,
            RolloverMode = entitlement.Rollover?.Mode ?? RolloverMode.None,
            CapPercent = entitlement.Rollover?.CapPercent,
            ExpiresAfterPeriods = entitlement.Rollover?.ExpiresAfterPeriods,
            TopUpEnabled = entitlement.TopUp is not null,
            TopUpThresholdPercent = entitlement.TopUp?.ThresholdPercent ?? 90,
            TopUpAmount = (entitlement.TopUp?.Amount ?? 0) / scale,
            TopUpValidMonths = entitlement.TopUp?.ValidMonths ?? 1,
            TopUpPrice = entitlement.TopUp?.Price ?? 0,
            OverageRate = entitlement.OverageRate,
            Purchases = entitlement.Purchases ?? [],
        };
    }

    /// <summary>
    /// Applies the posted rows to the stored entitlements: rows without a kind or marked to remove are dropped, the
    /// others update the entitlement with their id (keeping its purchases) or add one, with the purchase a row adds.
    /// </summary>
    /// <param name="stored">The stored entitlements.</param>
    /// <param name="rows">The posted rows.</param>
    /// <param name="purchasedUtc">When a purchase added now is bought; <see langword="null"/> ignores purchases (types).</param>
    /// <param name="setsPrices">Whether the person may see prices; when not, the stored ones are kept.</param>
    /// <returns>The entitlements.</returns>
    public static List<AgreementEntitlement> Apply(IEnumerable<AgreementEntitlement> stored, IEnumerable<EntitlementRowViewModel> rows, DateTime? purchasedUtc, bool setsPrices)
    {
        var existing = (stored ?? []).Where(entitlement => !string.IsNullOrEmpty(entitlement.Id)).ToDictionary(entitlement => entitlement.Id, StringComparer.Ordinal);
        var entitlements = new List<AgreementEntitlement>();

        foreach (var row in rows ?? [])
        {
            if (!Keeps(row) || row.Kind is not { } kind)
            {
                continue;
            }

            var entitlement = !string.IsNullOrEmpty(row.Id) && existing.TryGetValue(row.Id, out var found) ? found : new AgreementEntitlement();
            var scale = ScaleOf(kind);

            entitlement.Name = row.Name?.Trim();
            entitlement.Kind = kind;
            entitlement.Amount = kind == EntitlementKind.Unlimited ? 0 : row.Amount * scale;
            entitlement.Period = row.Period;
            entitlement.From = purchasedUtc is null ? null : row.From;
            entitlement.Rollover = new EntitlementRollover
            {
                Mode = row.RolloverMode,
                CapPercent = row.RolloverMode == RolloverMode.CarryCapped ? row.CapPercent : null,
                ExpiresAfterPeriods = row.RolloverMode == RolloverMode.None ? null : row.ExpiresAfterPeriods,
            };
            entitlement.TopUp = row.TopUpEnabled && kind != EntitlementKind.Unlimited
                ? new EntitlementTopUp
                {
                    ThresholdPercent = row.TopUpThresholdPercent,
                    Amount = row.TopUpAmount * scale,
                    ValidMonths = row.TopUpValidMonths,
                    Price = setsPrices ? row.TopUpPrice : entitlement.TopUp?.Price ?? 0,
                }
                : null;

            var overageRate = setsPrices ? row.OverageRate : entitlement.OverageRate;
            entitlement.OverageRate = kind == EntitlementKind.Hours && overageRate is >= 0m ? overageRate : null;
            entitlement.Purchases ??= [];

            if (purchasedUtc is not null && row.PurchaseAmount is { } amount && amount != 0 && row.PurchaseFrom is { } from && row.PurchaseTo is { } to)
            {
                entitlement.Purchases.Add(new EntitlementPurchase
                {
                    Amount = amount * scale,
                    From = from,
                    To = to,
                    CreatedUtc = purchasedUtc,
                });
            }

            entitlements.Add(entitlement);
        }

        return entitlements;
    }

    /// <summary>
    /// Tells whether a posted row is kept: one marked to remove, or without a kind, is dropped.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>Whether it is kept.</returns>
    public static bool Keeps(EntitlementRowViewModel row)
        => row is not null && !row.Remove && row.Kind is not null;

    private static decimal ScaleOf(EntitlementKind kind)
        => kind == EntitlementKind.Hours ? 60m : 1m;
}
