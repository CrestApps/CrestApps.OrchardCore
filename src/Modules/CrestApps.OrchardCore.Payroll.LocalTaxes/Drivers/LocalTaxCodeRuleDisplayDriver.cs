using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Drivers;

/// <summary>
/// The rows and the fields of how each state's local tax codes are found.
/// </summary>
internal sealed class LocalTaxCodeRuleDisplayDriver : DisplayDriver<LocalTaxCodeRule>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<LocalTaxCodeRuleDisplayDriver>("Rule");

    internal readonly IStringLocalizer S;

    public LocalTaxCodeRuleDisplayDriver(IStringLocalizer<LocalTaxCodeRuleDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(LocalTaxCodeRule entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.Jurisdiction} {entry.Source}".ToLowerInvariant();
        }

        return CombineAsync(
            View("LocalTaxCodeRule_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("LocalTaxCodeRule_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("LocalTaxCodeRule_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("LocalTaxCodeRule_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(LocalTaxCodeRule entry, BuildEditorContext context)
        => Initialize<LocalTaxCodeRuleViewModel>("LocalTaxCodeRuleFields_Edit", model =>
        {
            model.Jurisdiction = entry.Jurisdiction;
            model.Home = entry.Home;
            model.Work = entry.Work;
            model.Nonresident = entry.Nonresident;
            model.NonresidentCode = entry.NonresidentCode;
            model.NoMunicipalityCode = entry.NoMunicipalityCode;
            model.UnlistedHomeHasNoTax = entry.UnlistedHomeHasNoTax;
            model.HomeOfJanuary1 = entry.HomeOfJanuary1;
            model.CountiesWithoutCodes = string.Join(", ", entry.CountiesWithoutCodes ?? []);
            model.CityOfCounty = string.Join('\n', (entry.CityOfCounty ?? new Dictionary<string, string>()).Select(pair => $"{pair.Key} {pair.Value}"));
            model.Places = string.Join('\n', entry.Places ?? []);
            model.FirstDay = entry.FirstDay;
            model.LastDay = entry.LastDay;
            model.Source = entry.Source;
            model.Sources =
            [
                new(S["No code"], nameof(LocalTaxCodeSource.None)),
                new(S["The name of the county"], nameof(LocalTaxCodeSource.CountyName)),
                new(S["The county, from the places"], nameof(LocalTaxCodeSource.CountyList)),
                new(S["The school district, from the places"], nameof(LocalTaxCodeSource.SchoolDistrictList)),
                new(S["The municipality and school district, from the places"], nameof(LocalTaxCodeSource.SubdivisionList)),
                new(S["The FIPS code of the municipality"], nameof(LocalTaxCodeSource.MunicipalityFips)),
            ];
        }).Location(l => l.Zone("Content", "1").Card(_cardSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(LocalTaxCodeRule entry, UpdateEditorContext context)
    {
        var model = new LocalTaxCodeRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        entry.Jurisdiction = model.Jurisdiction;
        entry.Home = model.Home;
        entry.Work = model.Work;
        entry.Nonresident = model.Nonresident;
        entry.NonresidentCode = model.NonresidentCode?.Trim();
        entry.NoMunicipalityCode = model.NoMunicipalityCode?.Trim();
        entry.UnlistedHomeHasNoTax = model.UnlistedHomeHasNoTax;
        entry.HomeOfJanuary1 = model.HomeOfJanuary1;
        entry.CountiesWithoutCodes = (model.CountiesWithoutCodes ?? string.Empty).Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        entry.Places = Lines(model.Places);
        entry.FirstDay = model.FirstDay;
        entry.LastDay = model.LastDay;
        entry.Source = model.Source?.Trim();

        // A line that isn't a county and a city, or a county that is there twice, has no city, which the handler refuses.
        entry.CityOfCounty = Lines(model.CityOfCounty)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .GroupBy(parts => parts[0], StringComparer.Ordinal)
            .ToDictionary(
                county => county.Key,
                county => county.Count() == 1 && county.First() is [_, var city] ? city.ToUpperInvariant() : null,
                StringComparer.Ordinal);

        return Edit(entry, context);
    }

    private static string[] Lines(string text)
        => (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
