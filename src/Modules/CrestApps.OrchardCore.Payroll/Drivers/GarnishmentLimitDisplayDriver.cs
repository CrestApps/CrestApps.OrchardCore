using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the fields of the limits of garnishment orders.
/// </summary>
internal sealed class GarnishmentLimitDisplayDriver : DisplayDriver<GarnishmentLimit>
{
    private static readonly LocalizationSource _limitSource = LocalizationSource.Create<GarnishmentLimitDisplayDriver>("Limit");

    public override Task<IDisplayResult> DisplayAsync(GarnishmentLimit entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.Type} {entry.SourcePage}".ToLowerInvariant();
        }

        return CombineAsync(
            View("GarnishmentLimit_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("GarnishmentLimit_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("GarnishmentLimit_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("GarnishmentLimit_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(GarnishmentLimit limit, BuildEditorContext context)
        => Initialize<GarnishmentLimitViewModel>("GarnishmentLimitFields_Edit", model =>
        {
            model.Type = limit.Type;
            model.FirstDay = limit.FirstDay;
            model.LastDay = limit.LastDay;
            model.LimitPercent = limit.LimitPercent;
            model.LimitPercentWithDependents = limit.LimitPercentWithDependents;
            model.ArrearsPoints = limit.ArrearsPoints;
            model.ProtectedWeeklyAmount = limit.ProtectedWeeklyAmount;
            model.Priority = limit.Priority == 0 ? null : limit.Priority;
            model.Source = limit.Source;
            model.SourcePage = limit.SourcePage;
        }).Location(l => l.Zone("Content", "1").Card(_limitSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(GarnishmentLimit limit, UpdateEditorContext context)
    {
        var model = new GarnishmentLimitViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        limit.Type = model.Type;
        limit.FirstDay = model.FirstDay;
        limit.LastDay = model.LastDay;
        limit.LimitPercent = model.LimitPercent;
        limit.LimitPercentWithDependents = model.LimitPercentWithDependents;
        limit.ArrearsPoints = model.ArrearsPoints;
        limit.ProtectedWeeklyAmount = model.ProtectedWeeklyAmount;
        limit.Priority = model.Priority ?? 0;
        limit.Source = model.Source;
        limit.SourcePage = model.SourcePage;

        return Edit(limit, context);
    }
}
