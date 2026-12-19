using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.Drivers;

internal sealed class AccountingMappingDisplayDriver : DisplayDriver<AccountingMapping>
{
    private static readonly LocalizationSource _mappingSource = LocalizationSource.Create<AccountingMappingDisplayDriver>("Mapping");

    private readonly IEnumerable<IAccountingProvider> _providers;
    private readonly ISiteService _siteService;
    private readonly IPartyDirectory _parties;

    internal readonly IStringLocalizer S;

    public AccountingMappingDisplayDriver(
        IEnumerable<IAccountingProvider> providers,
        ISiteService siteService,
        IPartyDirectory parties,
        IStringLocalizer<AccountingMappingDisplayDriver> stringLocalizer)
    {
        _providers = providers;
        _siteService = siteService;
        _parties = parties;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(AccountingMapping mapping, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{mapping.LocalId} {mapping.LocalName} {mapping.ExternalId} {mapping.ExternalName}".ToLowerInvariant();
        }

        return CombineAsync(
            View("AccountingMapping_Fields_SummaryAdmin", mapping)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("AccountingMapping_Tags_SummaryAdmin", mapping)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("AccountingMapping_Buttons_SummaryAdmin", mapping).Location("Actions:5"),
            View("AccountingMapping_ActionsMenu_SummaryAdmin", mapping).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(AccountingMapping mapping, BuildEditorContext context)
        => Initialize<AccountingMappingViewModel>("AccountingMappingFields_Edit", async model =>
        {
            var providerName = mapping.ProviderName;
            var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

            if (context.IsNew && string.IsNullOrEmpty(providerName))
            {
                providerName = settings.ProviderName;
            }

            // The package's records are picked only from the package the sync is connected to.
            model.CanPickFromPackage = (string.IsNullOrEmpty(providerName) || providerName == settings.ProviderName) &&
                await AccountingRecordSearchEndpoints.FindSearchAsync(_providers, settings) is not null;

            model.ProviderName = providerName;
            model.Kind = mapping.Kind ?? AccountingSyncConstants.MappingKinds.Customer;
            model.LocalId = mapping.LocalId;
            model.LocalName = mapping.LocalName;
            model.ExternalId = mapping.ExternalId;
            model.ExternalName = mapping.ExternalName;
            model.Providers = _providers
                .Select(provider => new SelectListItem(provider.DisplayName, provider.Name))
                .ToList();

            // A mapping of a package whose feature is off since is kept, and shown by its technical name.
            if (!string.IsNullOrEmpty(providerName) && model.Providers.All(item => item.Value != providerName))
            {
                model.Providers.Add(new SelectListItem(providerName, providerName));
            }

            model.Kinds =
            [
                new SelectListItem(S["Customer"], AccountingSyncConstants.MappingKinds.Customer),
                new SelectListItem(S["Item"], AccountingSyncConstants.MappingKinds.Item),
                new SelectListItem(S["Tax code"], AccountingSyncConstants.MappingKinds.TaxCode),
            ];
        }).Location(l => l.Zone("Content", "1").Card(_mappingSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(AccountingMapping mapping, UpdateEditorContext context)
    {
        var model = new AccountingMappingViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        mapping.ProviderName = model.ProviderName;
        mapping.Kind = model.Kind;
        mapping.LocalId = PickedOrTyped(model.Kind == AccountingSyncConstants.MappingKinds.Customer ? model.PickedCustomerId : null, model.LocalId);
        mapping.LocalName = model.LocalName;
        mapping.ExternalId = PickedOrTyped(model.Kind is null ? null : model.PickedExternalIds?.GetValueOrDefault(model.Kind), model.ExternalId);
        mapping.ExternalName = model.ExternalName;

        // A picked customer is named as the site names it, unless a name was typed.
        if (string.IsNullOrWhiteSpace(mapping.LocalName) && model.Kind == AccountingSyncConstants.MappingKinds.Customer && PartyRef.TryParse(mapping.LocalId, out var party))
        {
            mapping.LocalName = await _parties.GetNameAsync(party);
        }

        return Edit(mapping, context);
    }

    /// <summary>
    /// The picked value when one is picked, the typed one otherwise.
    /// </summary>
    internal static string PickedOrTyped(string picked, string typed)
        => string.IsNullOrWhiteSpace(picked) ? typed : picked.Trim();
}
