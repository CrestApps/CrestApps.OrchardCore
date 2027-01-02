using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The rows of the agreement types list and the General and Entitlements cards of their editor.
/// </summary>
internal sealed class AgreementTypeDisplayDriver : DisplayDriver<AgreementType>
{
    private static readonly LocalizationSource _generalSource = LocalizationSource.Create<AgreementTypeDisplayDriver>("General");
    private static readonly LocalizationSource _renewalSource = LocalizationSource.Create<AgreementTypeDisplayDriver>("Renewal");
    private static readonly LocalizationSource _entitlementsSource = LocalizationSource.Create<AgreementTypeDisplayDriver>("Entitlements");

    private readonly IEnumerable<IAgreementKind> _kinds;
    private readonly AgreementBillingOptions _billing;
    private readonly AgreementRenewalOptions _renewals;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    public AgreementTypeDisplayDriver(
        IEnumerable<IAgreementKind> kinds,
        IOptions<AgreementBillingOptions> billing,
        IOptions<AgreementRenewalOptions> renewals,
        IStringLocalizerFactory localizerFactory,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AgreementTypeDisplayDriver> stringLocalizer)
    {
        _kinds = kinds;
        _billing = billing.Value;
        _renewals = renewals.Value;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(AgreementType type, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = type.Name?.ToLowerInvariant();
        }

        return Combine(
            View("AgreementType_Fields_SummaryAdmin", type)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<AgreementTypeKindViewModel>("AgreementType_Kind_SummaryAdmin", model =>
            {
                model.Type = type;
                model.KindName = KindName(type.Kind);
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Kind:5"),
            View("AgreementType_Buttons_SummaryAdmin", type).Location("Actions:5"),
            View("AgreementType_ActionsMenu_SummaryAdmin", type).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(AgreementType type, BuildEditorContext context)
        => BuildEditor(type, [], null);

    private CombinedResult BuildEditor(AgreementType type, IReadOnlyList<string> postedKeys, bool? currencyIsKept)
        => Combine(
            Initialize<AgreementTypeViewModel>("AgreementTypeFields_Edit", async model =>
            {
                model.Name = type.Name;
                model.Description = type.Description;
                model.Kind = type.Kind;
                model.TermMonths = type.TermMonths;
                model.Currency = type.Currency;
                model.CurrencyIsKept = currencyIsKept ?? !AgreementCurrencyRules.CanChange(type.Currency, AgreementCurrencyRules.HasAmounts(type), await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor));
                model.Enabled = type.Enabled;
                model.Kinds = [.. _kinds.Where(kind => kind.Name == type.Kind || AgreementBillingRules.Offers(_billing, kind.Name)).Select(kind => new SelectListItem(KindName(kind.Name), kind.Name, string.Equals(kind.Name, type.Kind, StringComparison.Ordinal)))];
            }).Location(l => l.Zone("Content", "1").Card(_generalSource, "10")),
            Initialize<AgreementEntitlementsViewModel>("AgreementEntitlements_Edit", async model =>
            {
                model.RoundingMinutes = type.RoundingMinutes;
                model.Rows = [.. (type.Entitlements ?? []).Select(AgreementEntitlementRows.ToRow)];
                model.RowKeys = postedKeys;
                model.Billing = _billing;
                model.Currency = type.Currency;
                model.ShowMoney = await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor);
            }).Location(l => l.Zone("Content", "2").Card(_entitlementsSource, "20")),
            Initialize<AgreementRenewalViewModel>("AgreementTypeRenewal_Edit", model => model.Read(type.RenewalPolicy, _renewals))
                .Location(l => l.Zone("Content", "3").Card(_renewalSource, "30")));

    public override async Task<IDisplayResult> UpdateAsync(AgreementType type, UpdateEditorContext context)
    {
        var model = new AgreementTypeViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        type.Name = model.Name?.Trim();
        type.Description = model.Description?.Trim();
        type.Kind = model.Kind;
        type.TermMonths = model.TermMonths;

        var seesMoney = await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor);
        var changesCurrency = AgreementCurrencyRules.CanChange(type.Currency, AgreementCurrencyRules.HasAmounts(type), seesMoney);

        if (changesCurrency)
        {
            type.Currency = string.IsNullOrWhiteSpace(model.Currency) ? null : model.Currency.Trim().ToUpperInvariant();
        }

        type.Enabled = model.Enabled;

        var renewal = new AgreementRenewalViewModel();
        await context.Updater.TryUpdateModelAsync(renewal, Prefix);
        type.RenewalPolicy = renewal.ToPolicy();

        var entitlements = new AgreementEntitlementsViewModel();
        await context.Updater.TryUpdateModelAsync(entitlements, Prefix);
        var rows = entitlements.Rows ?? [];
        var keys = AgreementRepeaterRows.KeysOfKept(rows, await AgreementRepeaterRows.ReadPostedKeysAsync(context.Updater, $"{Prefix}.{nameof(entitlements.Rows)}"), AgreementEntitlementRows.Keeps);
        type.RoundingMinutes = entitlements.RoundingMinutes;

        if (!seesMoney && !context.IsNew && AgreementEntitlementRows.LosesPrices(type.Entitlements, rows))
        {
            context.Updater.ModelState.AddModelError(Prefix, S["You can't see prices, so you can't remove an entitlement that has one, turn off its priced top-up or change the kind of one with an overage rate."]);
            keys = AgreementEntitlementRows.StoredKeys(type.Entitlements.Count);
        }
        else
        {
            type.Entitlements = AgreementEntitlementRows.Apply(type.Entitlements, rows, null, seesMoney);
        }

        return BuildEditor(type, keys, !changesCurrency);
    }

    private string KindName(string kind)
        => _kinds.FirstOrDefault(candidate => string.Equals(candidate.Name, kind, StringComparison.Ordinal)) is { } found
            ? _localizerFactory.Localize(found.DisplayName).Value
            : kind;
}
