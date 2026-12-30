using System.Globalization;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Taxation.Drivers;

/// <summary>
/// The rows of the payroll tax coverage list. The state's name comes from the address formats when Addresses is on.
/// </summary>
internal sealed class PayrollTaxCoverageDisplayDriver : DisplayDriver<PayrollTaxCoverage>
{
    private readonly IEnumerable<IAddressFormatProvider> _formats;

    public PayrollTaxCoverageDisplayDriver(IEnumerable<IAddressFormatProvider> formats)
    {
        _formats = formats;
    }

    public override async Task<IDisplayResult> DisplayAsync(PayrollTaxCoverage coverage, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        var parts = coverage.Jurisdiction.Split('-');
        var format = parts.Length == 2 && _formats.FirstOrDefault() is { } provider ? await provider.GetFormatAsync(parts[0]) : null;
        var name = parts.Length == 1 ? CountryName(parts[0]) : format?.FindRegion(parts[1])?.Name;

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{coverage.Jurisdiction} {name} {string.Join(' ', coverage.Taxes.Select(tax => tax.TaxCode))}".ToLowerInvariant();
        }

        void Fill(PayrollTaxCoverageRowViewModel model)
        {
            model.Coverage = coverage;
            model.Name = name;
            model.Sources = [.. coverage.Taxes.SelectMany(tax => tax.SourceIds).Distinct(StringComparer.Ordinal).Select(IncomeTaxSources.Find).Where(source => source is not null)];
        }

        return Combine(
            Initialize<PayrollTaxCoverageRowViewModel>("PayrollTaxCoverage_Fields_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<PayrollTaxCoverageRowViewModel>("PayrollTaxCoverage_Tags_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"));
    }

    private static string CountryName(string code)
    {
        try
        {
            return new RegionInfo(code).DisplayName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
