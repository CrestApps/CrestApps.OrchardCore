using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Shows and edits a procurement task.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class ProcurementTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, ProcurementTaskViewModel>
    where TActivity : ProcurementTaskActivity<TActivity>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<ProcurementTaskDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    public ProcurementTaskDisplayDriver(IStringLocalizer<ProcurementTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<ProcurementTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    protected override void EditActivity(TActivity activity, ProcurementTaskViewModel model)
        => model.RequisitionId = activity.RequisitionId;

    protected override void UpdateActivity(ProcurementTaskViewModel model, TActivity activity)
        => activity.RequisitionId = model.RequisitionId?.Trim();
}
