using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Rates.Drivers;

/// <summary>
/// Shows a work role in the list, and its editor.
/// </summary>
internal sealed class WorkRoleDisplayDriver : DisplayDriver<WorkRole>
{
    private static readonly LocalizationSource _workRoleSource = LocalizationSource.Create<WorkRoleDisplayDriver>("Work role");

    internal readonly IStringLocalizer S;

    public WorkRoleDisplayDriver(IStringLocalizer<WorkRoleDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(WorkRole role, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{role.Code} {role.Name}".ToLowerInvariant();
        }

        return CombineAsync(
            View("WorkRole_Fields_SummaryAdmin", role)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("WorkRole_Tags_SummaryAdmin", role)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("WorkRole_Buttons_SummaryAdmin", role).Location("Actions:5"),
            View("WorkRole_ActionsMenu_SummaryAdmin", role).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(WorkRole role, BuildEditorContext context)
        => Initialize<WorkRoleViewModel>("WorkRoleFields_Edit", model =>
        {
            model.Code = role.Code;
            model.Name = role.Name;
            model.Description = role.Description;
            model.Active = role.Active;
        }).Location(l => l.Zone("Content", "1").Card(_workRoleSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(WorkRole role, UpdateEditorContext context)
    {
        var model = new WorkRoleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        role.Code = model.Code;
        role.Name = model.Name;
        role.Description = model.Description;
        role.Active = model.Active;

        return Edit(role, context);
    }
}
