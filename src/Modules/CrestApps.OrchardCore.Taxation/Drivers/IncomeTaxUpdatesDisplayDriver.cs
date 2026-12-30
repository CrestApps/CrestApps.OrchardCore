using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Taxation.Drivers;

/// <summary>
/// The rows of the payroll tax updates list.
/// </summary>
internal sealed class IncomeTaxUpdatesDisplayDriver : DisplayDriver<ShippedIncomeTaxRules>
{
    private readonly IEnumerable<IAddressFormatProvider> _formats;

    public IncomeTaxUpdatesDisplayDriver(IEnumerable<IAddressFormatProvider> formats)
    {
        _formats = formats;
    }

    public override async Task<IDisplayResult> DisplayAsync(ShippedIncomeTaxRules set, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        var parts = set.Jurisdiction.Split('-');
        var format = parts.Length == 2 && _formats.FirstOrDefault() is { } provider ? await provider.GetFormatAsync(parts[0]) : null;
        var name = format?.FindRegion(parts[1])?.Name;

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{set.Jurisdiction} {name} {set.Year}".ToLowerInvariant();
        }

        void Fill(IncomeTaxUpdatesRowViewModel model)
        {
            model.Set = set;
            model.Name = name;
        }

        return Combine(
            Initialize<IncomeTaxUpdatesRowViewModel>("ShippedIncomeTaxRules_Fields_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<IncomeTaxUpdatesRowViewModel>("ShippedIncomeTaxRules_Tags_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            Initialize<IncomeTaxUpdatesRowViewModel>("ShippedIncomeTaxRules_Buttons_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Actions:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Actions:5"));
    }
}
