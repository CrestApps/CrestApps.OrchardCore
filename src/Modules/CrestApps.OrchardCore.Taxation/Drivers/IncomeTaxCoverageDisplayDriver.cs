using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Drivers;

/// <summary>
/// The rows and the fields of the taxes a site is expected to have rules for.
/// </summary>
internal sealed class IncomeTaxCoverageDisplayDriver : DisplayDriver<IncomeTaxCoverage>
{
    private static readonly LocalizationSource _taxSource = LocalizationSource.Create<IncomeTaxCoverageDisplayDriver>("Tax");

    private readonly IncomeTaxCategoryOptions _categories;
    private readonly IStringLocalizerFactory _localizerFactory;

    public IncomeTaxCoverageDisplayDriver(IOptions<IncomeTaxCategoryOptions> categories, IStringLocalizerFactory localizerFactory)
    {
        _categories = categories.Value;
        _localizerFactory = localizerFactory;
    }

    public override Task<IDisplayResult> DisplayAsync(IncomeTaxCoverage tax, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{tax.TaxCode} {tax.Jurisdiction} {tax.CollectedBy}".ToLowerInvariant();
        }

        return CombineAsync(
            View("IncomeTaxCoverage_Fields_SummaryAdmin", tax)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("IncomeTaxCoverage_Tags_SummaryAdmin", tax)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("IncomeTaxCoverage_Buttons_SummaryAdmin", tax).Location("Actions:5"),
            View("IncomeTaxCoverage_ActionsMenu_SummaryAdmin", tax).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(IncomeTaxCoverage tax, BuildEditorContext context)
        => Initialize<IncomeTaxCoverageViewModel>("IncomeTaxCoverageFields_Edit", model =>
        {
            model.TaxCode = tax.TaxCode;
            model.Jurisdiction = tax.Jurisdiction;
            model.CollectedBy = tax.CollectedBy;
            model.Category = tax.Category;
            model.ByPlaceOfWork = tax.ByPlaceOfWork;
            model.ExceptJurisdictions = string.Join(", ", tax.ExceptJurisdictions ?? []);
            model.Optional = tax.Optional;
            model.HasUnlistedPlaces = tax.HasUnlistedPlaces;
            model.EffectiveFrom = tax.EffectiveFrom;
            model.EffectiveTo = tax.EffectiveTo;
            model.Categories = [.. _categories.Categories.Select(category => new SelectListItem(_localizerFactory.Localize(category.DisplayName).Value, category.Name))];

            // A category of a pack that is off stays as it is.
            if (!string.IsNullOrEmpty(tax.Category) && model.Categories.All(option => option.Value != tax.Category))
            {
                model.Categories.Add(new SelectListItem(tax.Category, tax.Category));
            }
        }).Location(l => l.Zone("Content", "1").Card(_taxSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxCoverage tax, UpdateEditorContext context)
    {
        var model = new IncomeTaxCoverageViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        tax.TaxCode = model.TaxCode;
        tax.Jurisdiction = model.Jurisdiction;
        tax.CollectedBy = model.CollectedBy;
        tax.Category = model.Category;
        tax.ByPlaceOfWork = model.ByPlaceOfWork;
        tax.ExceptJurisdictions = [.. (model.ExceptJurisdictions ?? string.Empty).Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        tax.Optional = model.Optional;
        tax.HasUnlistedPlaces = model.HasUnlistedPlaces;
        tax.EffectiveFrom = model.EffectiveFrom;
        tax.EffectiveTo = model.EffectiveTo;

        return Edit(tax, context);
    }
}
