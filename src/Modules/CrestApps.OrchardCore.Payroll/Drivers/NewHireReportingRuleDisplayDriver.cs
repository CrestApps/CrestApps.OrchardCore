using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the fields of the days to report a new hire.
/// </summary>
internal sealed class NewHireReportingRuleDisplayDriver : DisplayDriver<NewHireReportingRule>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<NewHireReportingRuleDisplayDriver>("Rule");

    public override Task<IDisplayResult> DisplayAsync(NewHireReportingRule entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.Jurisdiction} {entry.SourcePage}".ToLowerInvariant();
        }

        return CombineAsync(
            View("NewHireReportingRule_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("NewHireReportingRule_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("NewHireReportingRule_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("NewHireReportingRule_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(NewHireReportingRule entry, BuildEditorContext context)
        => Initialize<NewHireReportingRuleViewModel>("NewHireReportingRuleFields_Edit", model =>
        {
            model.Jurisdiction = entry.Jurisdiction;
            model.Days = entry.Days;
            model.DaysAway = entry.DaysAway;
            model.FirstDay = entry.FirstDay;
            model.LastDay = entry.LastDay;
            model.Source = entry.Source;
            model.SourcePage = entry.SourcePage;
        }).Location(l => l.Zone("Content", "1").Card(_cardSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(NewHireReportingRule entry, UpdateEditorContext context)
    {
        var model = new NewHireReportingRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        entry.Jurisdiction = model.Jurisdiction;
        entry.Days = model.Days;
        entry.DaysAway = model.DaysAway;
        entry.FirstDay = model.FirstDay;
        entry.LastDay = model.LastDay;
        entry.Source = model.Source;
        entry.SourcePage = model.SourcePage;

        return Edit(entry, context);
    }
}
