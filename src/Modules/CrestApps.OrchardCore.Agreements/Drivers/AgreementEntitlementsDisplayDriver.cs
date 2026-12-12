using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The Entitlements card of the agreement editor: what the agreement gives (hours, money, incidents or unlimited work)
/// each period, what carries over, the automatic top-up and the purchases, with how each stands today.
/// </summary>
internal sealed class AgreementEntitlementsDisplayDriver : DisplayDriver<Agreement>
{
    private readonly IAgreementBalanceService _balances;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public AgreementEntitlementsDisplayDriver(IAgreementBalanceService balances, IClock clock, IStringLocalizer<AgreementEntitlementsDisplayDriver> stringLocalizer)
    {
        _balances = balances;
        _clock = clock;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
    {
        // An agreement that still counts its earlier hours keeps the Covered Hours card until entitlements are added.
        if (IsLegacy(agreement))
        {
            return null;
        }

        return Initialize<AgreementEntitlementsViewModel>("AgreementEntitlements_Edit", async model =>
        {
            model.RoundingMinutes = agreement.Hours?.RoundingMinutes ?? 0;
            model.Rows = [.. (agreement.Entitlements ?? []).Select(ToRow), new EntitlementRowViewModel()];

            if (!context.IsNew && agreement.Entitlements is { Count: > 0 })
            {
                model.Balances = await _balances.GetEntitlementBalancesAsync(agreement);
            }
        }).Location(l => l.Zone("Content", "2").Card(S["Entitlements"], "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        if (IsLegacy(agreement))
        {
            return null;
        }

        var model = new AgreementEntitlementsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var existing = (agreement.Entitlements ?? []).ToDictionary(entitlement => entitlement.Id ?? string.Empty, StringComparer.Ordinal);
        var entitlements = new List<AgreementEntitlement>();

        foreach (var row in model.Rows ?? [])
        {
            if (row.Remove || row.Kind is not { } kind)
            {
                continue;
            }

            var entitlement = !string.IsNullOrEmpty(row.Id) && existing.TryGetValue(row.Id, out var found) ? found : new AgreementEntitlement();
            var scale = kind == EntitlementKind.Hours ? 60m : 1m;

            entitlement.Name = row.Name?.Trim();
            entitlement.Kind = kind;
            entitlement.Amount = kind == EntitlementKind.Unlimited ? 0 : row.Amount * scale;
            entitlement.Period = row.Period;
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
                    Price = row.TopUpPrice,
                }
                : null;
            entitlement.Purchases ??= [];

            if (row.PurchaseAmount is { } amount && amount != 0 && row.PurchaseFrom is { } from && row.PurchaseTo is { } to)
            {
                entitlement.Purchases.Add(new EntitlementPurchase
                {
                    Amount = amount * scale,
                    From = from,
                    To = to,
                    CreatedUtc = _clock.UtcNow,
                });
            }

            entitlements.Add(entitlement);
        }

        agreement.Entitlements = entitlements;
        agreement.Hours ??= new AgreementHours();
        agreement.Hours.RoundingMinutes = model.RoundingMinutes;

        return Edit(agreement, context);
    }

    // An agreement made before entitlements, still counting its earlier hours.
    internal static bool IsLegacy(Agreement agreement)
        => agreement.Hours is { Kind: not AgreementHoursKind.None } && agreement.Entitlements is not { Count: > 0 };

    private static EntitlementRowViewModel ToRow(AgreementEntitlement entitlement)
    {
        var scale = entitlement.Kind == EntitlementKind.Hours ? 60m : 1m;

        return new EntitlementRowViewModel
        {
            Id = entitlement.Id,
            Name = entitlement.Name,
            Kind = entitlement.Kind,
            Amount = entitlement.Amount / scale,
            Period = entitlement.Period,
            RolloverMode = entitlement.Rollover?.Mode ?? RolloverMode.None,
            CapPercent = entitlement.Rollover?.CapPercent,
            ExpiresAfterPeriods = entitlement.Rollover?.ExpiresAfterPeriods,
            TopUpEnabled = entitlement.TopUp is not null,
            TopUpThresholdPercent = entitlement.TopUp?.ThresholdPercent ?? 90,
            TopUpAmount = (entitlement.TopUp?.Amount ?? 0) / scale,
            TopUpValidMonths = entitlement.TopUp?.ValidMonths ?? 1,
            TopUpPrice = entitlement.TopUp?.Price ?? 0,
            Purchases = entitlement.Purchases ?? [],
        };
    }
}
