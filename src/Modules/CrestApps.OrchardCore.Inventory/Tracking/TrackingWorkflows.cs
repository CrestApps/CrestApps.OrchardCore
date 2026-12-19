using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Procurement;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Starts when a serial number or lot is received.
/// </summary>
public sealed class TrackedUnitReceivedEvent : ProcurementEventActivity
{
    public TrackedUnitReceivedEvent(IStringLocalizer<TrackedUnitReceivedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.TrackedUnitReceived;

    public override LocalizedString DisplayText => S["Serial Number Received"];
}

/// <summary>
/// Starts when a serial number or lot is changed, such as its note, or more units of a lot arrive.
/// </summary>
public sealed class TrackedUnitUpdatedEvent : ProcurementEventActivity
{
    public TrackedUnitUpdatedEvent(IStringLocalizer<TrackedUnitUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.TrackedUnitUpdated;

    public override LocalizedString DisplayText => S["Serial Number Updated"];
}

/// <summary>
/// Starts when units of a serial number or lot are issued.
/// </summary>
public sealed class TrackedUnitIssuedEvent : ProcurementEventActivity
{
    public TrackedUnitIssuedEvent(IStringLocalizer<TrackedUnitIssuedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.TrackedUnitIssued;

    public override LocalizedString DisplayText => S["Serial Number Issued"];
}

/// <summary>
/// Starts when stock is held for a demand, such as a purchase requisition.
/// </summary>
public sealed class StockHeldEvent : ProcurementEventActivity
{
    public StockHeldEvent(IStringLocalizer<StockHeldEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.StockHeld;

    public override LocalizedString DisplayText => S["Stock Held"];
}

/// <summary>
/// Starts when stock held for a demand is let go.
/// </summary>
public sealed class StockHoldReleasedEvent : ProcurementEventActivity
{
    public StockHoldReleasedEvent(IStringLocalizer<StockHoldReleasedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.StockHoldReleased;

    public override LocalizedString DisplayText => S["Stock Hold Released"];
}

/// <summary>
/// Issues units of a stock item, by serial number for a serialized item, to a customer.
/// </summary>
public sealed class IssueStockTask : TaskActivity<IssueStockTask>
{
    private readonly IStockIssueService _issues;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    public IssueStockTask(IStockIssueService issues, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<IssueStockTask> stringLocalizer)
    {
        _issues = issues;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    private IStringLocalizer S { get; }

    public override LocalizedString Category => S["Procurement"];

    public override LocalizedString DisplayText => S["Issue Stock"];

    /// <summary>
    /// Gets or sets the stock item's id (Liquid).
    /// </summary>
    public string StockItemId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the serial numbers, separated by commas, for a serialized item (Liquid).
    /// </summary>
    public string SerialNumbers
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets how many units, for an item that isn't serialized (Liquid).
    /// </summary>
    public string Quantity
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the customer account the units go to (Liquid).
    /// </summary>
    public string AccountId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var serials = SerialNumberText.Split(await EvaluateAsync(SerialNumbers, workflowContext));
        var quantity = serials.Count > 0 ? serials.Count : int.TryParse(await EvaluateAsync(Quantity, workflowContext), out var value) ? value : 0;
        var result = await _issues.IssueAsync(new StockIssue
        {
            StockItemId = await EvaluateAsync(StockItemId, workflowContext),
            Quantity = quantity,
            SerialNumbers = serials,
            AccountId = await EvaluateAsync(AccountId, workflowContext),
            Reason = S["Issued by a workflow."].Value,
        }, new StockActor(null, S["Workflow"].Value));

        workflowContext.LastResult = result.Succeeded ? result.Units.Select(unit => unit.ItemId).ToArray() : string.Join(" ", result.Errors);

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
        => string.IsNullOrWhiteSpace(expression)
            ? null
            : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();
}

/// <summary>
/// The settings of <see cref="IssueStockTask"/>.
/// </summary>
public class IssueStockTaskViewModel
{
    public string StockItemId { get; set; }

    public string SerialNumbers { get; set; }

    public string Quantity { get; set; }

    public string AccountId { get; set; }
}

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

/// <summary>
/// Starts the serial number events after a unit is saved or issued, and the hold events after stock is held for a
/// demand or let go.
/// </summary>
internal sealed class TrackingWorkflowHandler : CatalogEntryHandlerBase<TrackedUnit>, IStockIssueObserver, IStockReservationObserver
{
    public override Task CreatedAsync(CreatedContext<TrackedUnit> context, CancellationToken cancellationToken = default)
        => TriggerAsync(InventoryConstants.Events.TrackedUnitReceived, context.Model, issue: null);

    public override Task UpdatedAsync(UpdatedContext<TrackedUnit> context, CancellationToken cancellationToken = default)
        => TriggerAsync(InventoryConstants.Events.TrackedUnitUpdated, context.Model, issue: null);

    public async Task IssuedAsync(StockIssueContext context, CancellationToken cancellationToken = default)
    {
        foreach (var unit in context.Units)
        {
            await TriggerAsync(InventoryConstants.Events.TrackedUnitIssued, unit, context.Issue);
        }
    }

    public Task ReservedAsync(StockReservation reservation, RecordRef demand, CancellationToken cancellationToken = default)
        => TriggerHoldAsync(InventoryConstants.Events.StockHeld, reservation, demand, reservation.Quantity);

    public Task ReleasedAsync(StockReservation reservation, RecordRef demand, int quantity, CancellationToken cancellationToken = default)
        => TriggerHoldAsync(InventoryConstants.Events.StockHoldReleased, reservation, demand, quantity);

    private static Task TriggerAsync(string name, TrackedUnit unit, StockIssue issue)
    {
        var input = new Dictionary<string, object>
        {
            ["UnitId"] = unit.ItemId,
            ["StockItemId"] = unit.StockItemId,
            ["Kind"] = unit.Kind.ToString(),
            ["Number"] = unit.Number,
            ["Status"] = unit.Status.ToString(),
            ["LocationId"] = unit.LocationId,
            ["Remaining"] = unit.Remaining,
            ["PurchaseOrderId"] = unit.PurchaseOrderId,
            ["AssetId"] = unit.AssetId,
            ["IssuedFor"] = issue is null || issue.IssuedFor.IsEmpty ? null : issue.IssuedFor.ToString(),
            ["AccountId"] = issue?.AccountId,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, unit.ItemId));

        return Task.CompletedTask;
    }

    private static Task TriggerHoldAsync(string name, StockReservation reservation, RecordRef demand, int quantity)
    {
        var input = new Dictionary<string, object>
        {
            ["ReservationId"] = reservation.ItemId,
            ["StockItemId"] = reservation.StockItemId,
            ["LocationId"] = reservation.LocationId,
            ["Demand"] = demand.ToString(),
            ["Quantity"] = quantity,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, reservation.ItemId));

        return Task.CompletedTask;
    }
}

internal sealed class TrackedUnitReceivedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.TrackedUnitReceived;

    protected override string DisplayText => "Serial Number Received";

    protected override string Description => "Starts when a serial number or a lot is received. " + UnitInput;
}

internal sealed class TrackedUnitUpdatedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.TrackedUnitUpdated;

    protected override string DisplayText => "Serial Number Updated";

    protected override string Description => "Starts when a serial number or a lot is changed. " + UnitInput;
}

internal sealed class TrackedUnitIssuedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.TrackedUnitIssued;

    protected override string DisplayText => "Serial Number Issued";

    protected override string Description => "Starts when units of a serial number or a lot are issued. " + UnitInput;
}

internal sealed class StockHeldEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.StockHeld;

    protected override string DisplayText => "Stock Held";

    protected override string Description => "Starts when stock is held for a demand, such as a purchase requisition. Input: ReservationId, StockItemId, LocationId, Demand and Quantity.";
}

internal sealed class StockHoldReleasedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.StockHoldReleased;

    protected override string DisplayText => "Stock Hold Released";

    protected override string Description => "Starts when stock held for a demand is let go. Input: ReservationId, StockItemId, LocationId, Demand and Quantity.";
}

/// <summary>
/// Describes a tracking event to CrestApps Recipes.
/// </summary>
internal abstract class ProcurementEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string UnitInput = "Input: UnitId, StockItemId, Kind, Number, Status, LocationId, Remaining, PurchaseOrderId, AssetId, IssuedFor and AccountId.";

    protected override string Category => "Procurement";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes <see cref="IssueStockTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class IssueStockTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(IssueStockTask);

    protected override string DisplayText => "Issue Stock";

    protected override string Description => "Issues units of a stock item, by serial number for a serialized item, to a customer.";

    protected override string Category => "Procurement";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("StockItemId", WorkflowActivitySchemaBuilders.String("The stock item's id. A plain string that supports Liquid."));
        yield return ("SerialNumbers", WorkflowActivitySchemaBuilders.String("The serial numbers, separated by commas, for a serialized item. Supports Liquid."));
        yield return ("Quantity", WorkflowActivitySchemaBuilders.String("How many units, for an item that isn't serialized. Supports Liquid."));
        yield return ("AccountId", WorkflowActivitySchemaBuilders.String("The customer account the units go to. Supports Liquid."));
    }
}
