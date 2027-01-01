using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using OrchardCore;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the fields of the pay a state counts differently.
/// </summary>
internal sealed class PayCodeStateRuleDisplayDriver : DisplayDriver<PayCodeStateRule>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<PayCodeStateRuleDisplayDriver>("Rule");

    private readonly IncomeTaxCategoryOptions _categories;
    private readonly IStringLocalizerFactory _localizerFactory;

    public PayCodeStateRuleDisplayDriver(IOptions<IncomeTaxCategoryOptions> categories, IStringLocalizerFactory localizerFactory)
    {
        _categories = categories.Value;
        _localizerFactory = localizerFactory;
    }

    public override Task<IDisplayResult> DisplayAsync(PayCodeStateRule entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.Jurisdiction} {entry.Category} {string.Join(' ', entry.FormBoxes ?? [])}".ToLowerInvariant();
        }

        return CombineAsync(
            View("PayCodeStateRule_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("PayCodeStateRule_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("PayCodeStateRule_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("PayCodeStateRule_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(PayCodeStateRule entry, BuildEditorContext context)
        => Initialize<PayCodeStateRuleViewModel>("PayCodeStateRuleFields_Edit", model =>
        {
            model.Jurisdiction = entry.Jurisdiction;
            model.Category = entry.Category;
            model.FormBoxes = string.Join(", ", entry.FormBoxes ?? []);
            model.Treatment = entry.Treatment;
            model.EmployerContributions = entry.EmployerContributions;
            model.FirstDay = entry.FirstDay;
            model.LastDay = entry.LastDay;
            model.Source = entry.Source;
            model.SourcePage = entry.SourcePage;
            model.Categories = [.. _categories.Categories.Select(category => new SelectListItem(_localizerFactory.Localize(category.DisplayName).Value, category.Name))];
        }).Location(l => l.Zone("Content", "1").Card(_cardSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(PayCodeStateRule entry, UpdateEditorContext context)
    {
        var model = new PayCodeStateRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        entry.Jurisdiction = model.Jurisdiction;
        entry.Category = model.Category;
        entry.FormBoxes = [.. (model.FormBoxes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        entry.Treatment = model.Treatment;
        entry.EmployerContributions = model.EmployerContributions;
        entry.FirstDay = model.FirstDay;
        entry.LastDay = model.LastDay;
        entry.Source = model.Source;
        entry.SourcePage = model.SourcePage;

        return Edit(entry, context);
    }
}
