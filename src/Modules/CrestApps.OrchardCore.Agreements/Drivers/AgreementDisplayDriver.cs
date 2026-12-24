using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The row of an agreement in the list, in both admin list layouts, and the general fields of its editor. The rules are
/// the agreement's handler's, for the editor and recipes alike.
/// </summary>
internal sealed class AgreementDisplayDriver : DisplayDriver<Agreement>
{
    private readonly ITimeZoneSelectListProvider _timeZones;
    private readonly IContentManager _contentManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IEnumerable<IAgreementKind> _kinds;
    private readonly AgreementBillingOptions _billing;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly AgreementStore _store;
    private readonly IEnumerable<IAgreementTermsValidator> _terms;
    private readonly IAuthorizationService _authorizationService;

    // Whether the currency was kept by the post, before what was posted could look like prices of the agreement.
    private bool? _currencyIsKept;

    internal readonly IStringLocalizer S;

    public AgreementDisplayDriver(
        ITimeZoneSelectListProvider timeZones,
        IContentManager contentManager,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IAgreementKind> kinds,
        IOptions<AgreementBillingOptions> billing,
        IStringLocalizerFactory localizerFactory,
        AgreementStore store,
        IEnumerable<IAgreementTermsValidator> terms,
        IAuthorizationService authorizationService,
        IStringLocalizer<AgreementDisplayDriver> stringLocalizer)
    {
        _timeZones = timeZones;
        _contentManager = contentManager;
        _httpContextAccessor = httpContextAccessor;
        _kinds = kinds;
        _billing = billing.Value;
        _localizerFactory = localizerFactory;
        _store = store;
        _terms = terms;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(Agreement agreement, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{agreement.Number} {agreement.Name}".ToLowerInvariant();
        }

        return Combine(
            View("Agreement_Fields_SummaryAdmin", agreement)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("Agreement_Status_SummaryAdmin", agreement)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("Agreement_Buttons_SummaryAdmin", agreement).Location("Actions:5"),
            View("Agreement_ActionsMenu_SummaryAdmin", agreement).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => Initialize<AgreementViewModel>("AgreementFields_Edit", async model =>
        {
            model.Number = agreement.Number;
            model.EditVersion = context.IsNew ? null : StoredVersionOf(agreement);
            model.Name = agreement.Name;
            model.Status = agreement.Status;
            model.StatusMoves = !context.IsNew;
            model.AccountId = agreement.AccountId;
            model.StartDate = agreement.StartDate;
            model.EndDate = agreement.EndDate;
            model.TimeZoneId = agreement.TimeZoneId;
            model.ExpiringNoticeDays = agreement.ExpiringNoticeDays;
            model.Notes = agreement.Notes;
            model.Kind = agreement.Kind;
            model.Currency = agreement.Currency;
            model.CurrencyIsMissing = !context.IsNew && AgreementCurrencyRules.IsMissing(_store.StoredOf(agreement.ItemId) ?? agreement, _terms);
            model.CurrencyIsKept = _currencyIsKept ?? !await CanChangeCurrencyAsync(agreement);
            model.Kinds = [.. _kinds.Where(kind => kind.Name == agreement.Kind || AgreementBillingRules.Offers(_billing, kind.Name)).Select(kind => new SelectListItem(_localizerFactory.Localize(kind.DisplayName).Value, kind.Name, string.Equals(kind.Name, agreement.Kind, StringComparison.Ordinal)))];
            model.TimeZones = await GetTimeZonesAsync(agreement);

            if (!string.IsNullOrEmpty(agreement.AccountId) && await _contentManager.GetAsync(agreement.AccountId, VersionOptions.Latest) is { } account)
            {
                model.AccountName = account.DisplayText;
            }
        }).Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        var model = new AgreementViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The agreement's rules refuse a form opened before someone else's change. The page comes back with what was typed;
        // the agreement as it is now opens with the page itself.
        if (!context.IsNew)
        {
            _store.ExpectVersion(agreement.ItemId, model.EditVersion);
        }

        // The editor's rules, which the tools that change agreements without the editor apply too. The status is not
        // edited here: it moves only through the Lifecycle card's buttons (IAgreementLifecycleService), which keep to
        // the moves its state allows and tell the agreement's observers, such as billing.
        AgreementEditorRules.ApplyGeneralFields(agreement, new AgreementGeneralFields
        {
            Name = model.Name,
            Status = agreement.Status,
            AccountId = model.AccountId,
            StartDate = model.StartDate,
            EndDate = model.EndDate,
            TimeZoneId = model.TimeZoneId,
            ExpiringNoticeDays = model.ExpiringNoticeDays,
            Notes = model.Notes,
        });

        agreement.Kind = string.IsNullOrWhiteSpace(model.Kind) ? null : model.Kind;

        // A new agreement made from a type or as a copy has prices too.
        _currencyIsKept = !await CanChangeCurrencyAsync(agreement);

        if (_currencyIsKept == false)
        {
            agreement.Currency = string.IsNullOrWhiteSpace(model.Currency) ? null : model.Currency.Trim().ToUpperInvariant();
        }

        return Edit(agreement, context);
    }

    // One without a time zone, such as an imported one, is shown as it is: without a choice for it, the page would choose
    // the first zone of the list, and saving it would count its days in that one.
    private async Task<List<SelectListItem>> GetTimeZonesAsync(Agreement agreement)
    {
        var options = await _timeZones.GetTimeZoneOptionsAsync(agreement.TimeZoneId, _httpContextAccessor.HttpContext?.RequestAborted ?? default);

        if (string.IsNullOrEmpty((_store.StoredOf(agreement.ItemId) ?? agreement).TimeZoneId))
        {
            options.Insert(0, new SelectListItem(S["Not set (its days are counted in UTC)"], string.Empty, string.IsNullOrEmpty(agreement.TimeZoneId)));
        }

        return options;
    }

    private async Task<bool> CanChangeCurrencyAsync(Agreement agreement)
        => AgreementEditorRules.CanChangeCurrency(_store.StoredOf(agreement.ItemId) ?? agreement, await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor), _terms);

    // Of the agreement as it is stored: the cards may have changed this one already.
    private string StoredVersionOf(Agreement agreement)
        => AgreementChanges.VersionOf(_store.StoredOf(agreement.ItemId) ?? agreement);
}
