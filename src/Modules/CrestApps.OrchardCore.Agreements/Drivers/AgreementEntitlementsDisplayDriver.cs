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
        // An agreement that still counts its earlier hours keeps the Covered Hours card until they are set to none.
        if (IsLegacy(agreement))
        {
            return null;
        }

        return Initialize<AgreementEntitlementsViewModel>("AgreementEntitlements_Edit", async model =>
        {
            model.RoundingMinutes = agreement.Hours?.RoundingMinutes ?? 0;
            model.Rows = [.. (agreement.Entitlements ?? []).Select(AgreementEntitlementRows.ToRow), new EntitlementRowViewModel()];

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

        agreement.Entitlements = AgreementEntitlementRows.Apply(agreement.Entitlements, model.Rows, _clock.UtcNow);
        agreement.Hours ??= new AgreementHours();
        agreement.Hours.RoundingMinutes = model.RoundingMinutes;

        return Edit(agreement, context);
    }

    // An agreement made before entitlements, still counting its earlier hours.
    internal static bool IsLegacy(Agreement agreement)
        => agreement.Hours is { Kind: not AgreementHoursKind.None } && agreement.Entitlements is not { Count: > 0 };
}
