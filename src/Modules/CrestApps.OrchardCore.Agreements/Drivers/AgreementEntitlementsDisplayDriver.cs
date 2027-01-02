using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The Entitlements card of the agreement editor: what the agreement gives (hours, money, incidents or unlimited work)
/// each period, what carries over, the automatic top-up and the purchases, with how each stands today.
/// </summary>
internal sealed class AgreementEntitlementsDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _entitlementsSource = LocalizationSource.Create<AgreementEntitlementsDisplayDriver>("Entitlements");

    private readonly IAgreementBalanceService _balances;
    private readonly AgreementBillingOptions _billing;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public AgreementEntitlementsDisplayDriver(
        IAgreementBalanceService balances,
        IOptions<AgreementBillingOptions> billing,
        IClock clock,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AgreementEntitlementsDisplayDriver> stringLocalizer)
    {
        _balances = balances;
        _billing = billing.Value;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// The name the card's fields are posted under. Each card of the editor has its own, as each has a list named
    /// <c>Rows</c>.
    /// </summary>
    internal const string FieldPrefix = "AgreementEntitlements";

    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => BuildEditor(agreement, context, []);

    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        if (IsLegacy(agreement))
        {
            return null;
        }

        var model = new AgreementEntitlementsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var rows = model.Rows ?? [];
        var keys = AgreementRepeaterRows.KeysOfKept(rows, await AgreementRepeaterRows.ReadPostedKeysAsync(context.Updater, $"{Prefix}.{nameof(model.Rows)}"), AgreementEntitlementRows.Keeps);

        var seesMoney = await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor);

        // A new agreement loses nothing: what it was filled with stays with its type, or the agreement it copies.
        if (!seesMoney && !context.IsNew && AgreementEntitlementRows.LosesPrices(agreement.Entitlements, rows))
        {
            context.Updater.ModelState.AddModelError(Prefix, S["You can't see prices, so you can't remove an entitlement that has one, turn off its priced top-up or change the kind of one with an overage rate."]);

            return BuildEditor(agreement, context, AgreementEntitlementRows.StoredKeys(agreement.Entitlements.Count));
        }

        agreement.Entitlements = AgreementEntitlementRows.Apply(agreement.Entitlements, rows, _clock.UtcNow, seesMoney);
        agreement.Hours ??= new AgreementHours();
        agreement.Hours.RoundingMinutes = model.RoundingMinutes;

        return BuildEditor(agreement, context, keys);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(Agreement model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? FieldPrefix : $"{htmlFieldPrefix}.{FieldPrefix}";

    // An agreement made before entitlements, still counting its earlier hours.
    internal static bool IsLegacy(Agreement agreement)
        => agreement.Hours is { Kind: not AgreementHoursKind.None } && agreement.Entitlements is not { Count: > 0 };

    private ShapeResult BuildEditor(Agreement agreement, BuildEditorContext context, IReadOnlyList<string> postedKeys)
    {
        // An agreement that still counts its earlier hours keeps the Covered Hours card until they are set to none.
        if (IsLegacy(agreement))
        {
            return null;
        }

        return Initialize<AgreementEntitlementsViewModel>("AgreementEntitlements_Edit", async model =>
        {
            model.RoundingMinutes = agreement.Hours?.RoundingMinutes ?? 0;
            model.Rows = [.. (agreement.Entitlements ?? []).Select(AgreementEntitlementRows.ToRow)];
            model.RowKeys = postedKeys;
            model.Billing = _billing;
            model.HasDates = true;
            model.Currency = agreement.Currency;
            model.ShowMoney = await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor);

            if (!context.IsNew && agreement.Entitlements is { Count: > 0 })
            {
                model.Balances = await _balances.GetEntitlementBalancesAsync(agreement);

                // Before its last period is settled, it is known when late work will be over.
                var until = agreement.PeriodsSettled ? agreement.LateWorkUntil : AgreementPeriods.LastDayOf(agreement)?.AddDays(AgreementsConstants.LateWorkDays);
                model.LateWorkUntil = until >= AgreementPeriods.DayOf(agreement, _clock.UtcNow) ? until : null;
            }
        }).Location(l => l.Zone("Content", "2").Card(_entitlementsSource, "20"));
    }
}
