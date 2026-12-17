using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Taxation.Drivers;

internal sealed class TaxJurisdictionDisplayDriver : DisplayDriver<TaxJurisdiction>
{
    private static readonly LocalizationSource _locationSource = LocalizationSource.Create<TaxJurisdictionDisplayDriver>("Location");
    private static readonly LocalizationSource _effectiveDatesSource = LocalizationSource.Create<TaxJurisdictionDisplayDriver>("Effective dates");

    private readonly INamedCatalog<TaxJurisdiction> _jurisdictionStore;
    private readonly ICountryService _countryService;

    internal readonly IStringLocalizer S;

    public TaxJurisdictionDisplayDriver(
        INamedCatalog<TaxJurisdiction> jurisdictionStore,
        ICountryService countryService,
        IStringLocalizer<TaxJurisdictionDisplayDriver> stringLocalizer)
    {
        _jurisdictionStore = jurisdictionStore;
        _countryService = countryService;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(TaxJurisdiction jurisdiction, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = jurisdiction.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("TaxJurisdiction_Fields_SummaryAdmin", jurisdiction)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("TaxJurisdiction_DefaultTags_SummaryAdmin", jurisdiction)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("TaxJurisdiction_Buttons_SummaryAdmin", jurisdiction).Location("Actions:5"),
            View("TaxJurisdiction_DefaultMeta_SummaryAdmin", jurisdiction)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }

    public override IDisplayResult Edit(TaxJurisdiction jurisdiction, BuildEditorContext context)
    {
        return Combine(
            Initialize<TaxJurisdictionViewModel>("TaxJurisdictionFields_Edit", async model =>
            {
                Populate(model, jurisdiction, context);

                model.Levels =
                [
                    new SelectListItem(S["Country"], nameof(JurisdictionLevel.Country)),
                    new SelectListItem(S["State"], nameof(JurisdictionLevel.State)),
                    new SelectListItem(S["Province"], nameof(JurisdictionLevel.Province)),
                    new SelectListItem(S["Region"], nameof(JurisdictionLevel.Region)),
                    new SelectListItem(S["County"], nameof(JurisdictionLevel.County)),
                    new SelectListItem(S["City"], nameof(JurisdictionLevel.City)),
                    new SelectListItem(S["Special district"], nameof(JurisdictionLevel.Special)),
                    new SelectListItem(S["Other"], nameof(JurisdictionLevel.Other)),
                ];

                var jurisdictions = await _jurisdictionStore.GetAllAsync();

                model.Parents = jurisdictions
                    .Where(j => !string.Equals(j.ItemId, jurisdiction.ItemId, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(j => j.Name)
                    .Select(j => new SelectListItem(j.Name, j.ItemId))
                    .ToList();
            }).Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
            Initialize<TaxJurisdictionViewModel>("TaxJurisdictionLocation_Edit", async model =>
            {
                Populate(model, jurisdiction, context);

                var countries = await _countryService.GetCountriesAsync();

                model.Countries =
                [
                    new SelectListItem(S["Select a country"], string.Empty),
                    .. countries
                        .Select(country => new SelectListItem($"{country.Name} ({country.Code})", country.Code)),
                ];

                if (!string.IsNullOrEmpty(jurisdiction.Country) &&
                    !model.Countries.Any(item => string.Equals(item.Value, jurisdiction.Country, StringComparison.OrdinalIgnoreCase)))
                {
                    model.Countries.Insert(1, new SelectListItem(jurisdiction.Country, jurisdiction.Country));
                }
            }).Location(l => l.Zone("Content", "2").Card(_locationSource, "20")),
            Initialize<TaxJurisdictionViewModel>("TaxJurisdictionDates_Edit", model => Populate(model, jurisdiction, context))
                .Location(l => l.Zone("Content", "3").Card(_effectiveDatesSource, "30")));
    }

    private static void Populate(TaxJurisdictionViewModel model, TaxJurisdiction jurisdiction, BuildEditorContext context)
    {
        model.IsNew = context.IsNew;
        model.Name = jurisdiction.Name;
        model.Code = jurisdiction.Code;
        model.Level = jurisdiction.Level;
        model.Country = jurisdiction.Country;
        model.Region = jurisdiction.Region;
        model.County = jurisdiction.County;
        model.City = jurisdiction.City;
        model.PostalCode = jurisdiction.PostalCode;
        model.ParentId = jurisdiction.ParentId;
        model.EffectiveFromUtc = jurisdiction.EffectiveFromUtc;
        model.EffectiveToUtc = jurisdiction.EffectiveToUtc;
    }

    public override async Task<IDisplayResult> UpdateAsync(TaxJurisdiction jurisdiction, UpdateEditorContext context)
    {
        var model = new TaxJurisdictionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (context.IsNew)
        {
            jurisdiction.Name = model.Name?.Trim();
        }

        jurisdiction.Code = model.Code?.Trim();
        jurisdiction.Level = model.Level;
        jurisdiction.Country = model.Country?.Trim();
        jurisdiction.Region = model.Region?.Trim();
        jurisdiction.County = model.County?.Trim();
        jurisdiction.City = model.City?.Trim();
        jurisdiction.PostalCode = model.PostalCode?.Trim();
        jurisdiction.ParentId = string.IsNullOrEmpty(model.ParentId) ? null : model.ParentId;
        jurisdiction.EffectiveFromUtc = model.EffectiveFromUtc;
        jurisdiction.EffectiveToUtc = model.EffectiveToUtc;

        return Edit(jurisdiction, context);
    }
}
