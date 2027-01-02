using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Shows and edits <see cref="IssueStockTask"/>.
/// </summary>
public sealed class IssueStockTaskDisplayDriver : ActivityDisplayDriver<IssueStockTask, IssueStockTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<IssueStockTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    public IssueStockTaskDisplayDriver(IStringLocalizer<IssueStockTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(IssueStockTask activity, BuildEditorContext context)
        => Initialize<IssueStockTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    protected override void EditActivity(IssueStockTask activity, IssueStockTaskViewModel model)
    {
        model.StockItemId = activity.StockItemId;
        model.SerialNumbers = activity.SerialNumbers;
        model.Quantity = activity.Quantity;
        model.AccountId = activity.AccountId;
    }

    protected override void UpdateActivity(IssueStockTaskViewModel model, IssueStockTask activity)
    {
        activity.StockItemId = model.StockItemId?.Trim();
        activity.SerialNumbers = model.SerialNumbers?.Trim();
        activity.Quantity = model.Quantity?.Trim();
        activity.AccountId = model.AccountId?.Trim();
    }
}
