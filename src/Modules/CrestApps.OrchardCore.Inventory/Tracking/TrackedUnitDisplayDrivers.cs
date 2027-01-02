using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Renders a serial number or lot as a row of Commerce › Serial Numbers, in both layouts (List and Grid).
/// </summary>
internal sealed class TrackedUnitDisplayDriver : DisplayDriver<TrackedUnit>
{
    private readonly IInventoryLocationService _locations;

    public TrackedUnitDisplayDriver(IInventoryLocationService locations)
    {
        _locations = locations;
    }

    public override async Task<IDisplayResult> DisplayAsync(TrackedUnit unit, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{unit.Number} {unit.Title}".Trim().ToLowerInvariant();
        }

        var locationName = (await _locations.GetLocationsAsync()).FirstOrDefault(location => location.LocationId == unit.LocationId)?.Name ?? unit.LocationId;

        void Fill(TrackedUnitRowViewModel model)
        {
            model.Unit = unit;
            model.LocationName = locationName;
        }

        return Combine(
            Initialize<TrackedUnitRowViewModel>("TrackedUnit_Fields_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<TrackedUnitRowViewModel>("TrackedUnit_Status_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            Initialize<TrackedUnitRowViewModel>("TrackedUnit_Meta_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Item:1"),
            Initialize<TrackedUnitRowViewModel>("TrackedUnit_Description_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            Initialize<TrackedUnitRowViewModel>("TrackedUnit_Buttons_SummaryAdmin", Fill).Location("Actions:5"));
    }
}

/// <summary>
/// Builds the page of a serial number or lot, in cards by placement: its details, its history and, for someone who
/// manages inventory while units are in stock, the issue of them.
/// </summary>
internal sealed class TrackedUnitEditDisplayDriver : DisplayDriver<TrackedUnitEditViewModel>
{
    private static readonly LocalizationSource _detailsSource = LocalizationSource.Create<TrackedUnitEditDisplayDriver>("Details");
    private static readonly LocalizationSource _historySource = LocalizationSource.Create<TrackedUnitEditDisplayDriver>("History");
    private static readonly LocalizationSource _issueSource = LocalizationSource.Create<TrackedUnitEditDisplayDriver>("Issue");

    internal readonly IStringLocalizer S;

    public TrackedUnitEditDisplayDriver(IStringLocalizer<TrackedUnitEditDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(TrackedUnitEditViewModel model, BuildEditorContext context)
    {
        var results = new List<IDisplayResult>
        {
            Initialize<TrackedUnitEditViewModel>("TrackedUnitDetails_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "1").Card(_detailsSource, "10")),
            Initialize<TrackedUnitEditViewModel>("TrackedUnitHistory_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "2").Card(_historySource, "20")),
        };

        if (model.CanManage && model.Unit?.Remaining > 0)
        {
            results.Add(Initialize<TrackedUnitEditViewModel>("TrackedUnitIssue_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "3").Card(_issueSource, "30")));
        }

        return Combine(results.ToArray());
    }

    // The fields keep the names the page posts, which the controller reads.
    protected override void BuildPrefix(TrackedUnitEditViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(TrackedUnitEditViewModel source, TrackedUnitEditViewModel model)
    {
        model.UnitId = source.UnitId;
        model.Note = source.Note;
        model.ExpiresOn = source.ExpiresOn;
        model.Unit = source.Unit;
        model.LocationName = source.LocationName;
        model.CanManage = source.CanManage;
        model.AccountSearchEndpoint = source.AccountSearchEndpoint;
        model.AccountNames = source.AccountNames;
        model.LocationNames = source.LocationNames;
        model.AssetUrl = source.AssetUrl;
    }
}
