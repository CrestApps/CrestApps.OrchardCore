using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.Drivers;

internal sealed class AccountingMappingDisplayDriver : DisplayDriver<AccountingMapping>
{
    private readonly IEnumerable<IAccountingProvider> _providers;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    public AccountingMappingDisplayDriver(
        IEnumerable<IAccountingProvider> providers,
        ISiteService siteService,
        IStringLocalizer<AccountingMappingDisplayDriver> stringLocalizer)
    {
        _providers = providers;
        _siteService = siteService;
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

            if (context.IsNew && string.IsNullOrEmpty(providerName))
            {
                providerName = (await _siteService.GetSettingsAsync<AccountingSyncSettings>()).ProviderName;
            }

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
        }).Location(l => l.Zone("Content", "1").Card(S["Mapping"], "10"));

    public override async Task<IDisplayResult> UpdateAsync(AccountingMapping mapping, UpdateEditorContext context)
    {
        var model = new AccountingMappingViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        mapping.ProviderName = model.ProviderName;
        mapping.Kind = model.Kind;
        mapping.LocalId = model.LocalId;
        mapping.LocalName = model.LocalName;
        mapping.ExternalId = model.ExternalId;
        mapping.ExternalName = model.ExternalName;

        return Edit(mapping, context);
    }
}
