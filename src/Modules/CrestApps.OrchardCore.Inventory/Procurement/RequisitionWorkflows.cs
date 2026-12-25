using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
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

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// An event of procurement: it has no settings and one outcome.
/// </summary>
public abstract class ProcurementEventActivity : EventActivity
{
    protected ProcurementEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected IStringLocalizer S { get; }

    public override LocalizedString Category => S["Procurement"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Starts when a purchase requisition is created.
/// </summary>
public sealed class PurchaseRequisitionCreatedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionCreatedEvent(IStringLocalizer<PurchaseRequisitionCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionCreated;

    public override LocalizedString DisplayText => S["Purchase Requisition Created"];
}

/// <summary>
/// Starts when a purchase requisition is changed.
/// </summary>
public sealed class PurchaseRequisitionUpdatedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionUpdatedEvent(IStringLocalizer<PurchaseRequisitionUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionUpdated;

    public override LocalizedString DisplayText => S["Purchase Requisition Updated"];
}

/// <summary>
/// Starts when a purchase requisition is deleted.
/// </summary>
public sealed class PurchaseRequisitionDeletedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionDeletedEvent(IStringLocalizer<PurchaseRequisitionDeletedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionDeleted;

    public override LocalizedString DisplayText => S["Purchase Requisition Deleted"];
}

/// <summary>
/// Starts when a purchase requisition moves to another status: submitted, ordered, received, delivered or canceled.
/// </summary>
public sealed class PurchaseRequisitionStatusChangedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionStatusChangedEvent(IStringLocalizer<PurchaseRequisitionStatusChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionStatusChanged;

    public override LocalizedString DisplayText => S["Purchase Requisition Status Changed"];
}

/// <summary>
/// A procurement task that reads ids from Liquid expressions.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class ProcurementTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    protected ProcurementTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    protected IStringLocalizer S { get; }

    public override LocalizedString Category => S["Procurement"];

    /// <summary>
    /// Gets or sets the requisition's id, or ids separated by commas (Liquid).
    /// </summary>
    public string RequisitionId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    protected async Task<IReadOnlyList<string>> RequisitionIdsAsync(WorkflowExecutionContext workflowContext)
    {
        var value = string.IsNullOrWhiteSpace(RequisitionId)
            ? null
            : await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(RequisitionId), workflowContext, null);

        return string.IsNullOrWhiteSpace(value)
            ? []
            : [.. value.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)];
    }
}

/// <summary>
/// Sends a draft requisition to purchasing.
/// </summary>
public sealed class SubmitPurchaseRequisitionTask : ProcurementTaskActivity<SubmitPurchaseRequisitionTask>
{
    private readonly IPurchaseRequisitionService _requisitions;

    public SubmitPurchaseRequisitionTask(IPurchaseRequisitionService requisitions, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SubmitPurchaseRequisitionTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _requisitions = requisitions;
    }

    public override LocalizedString DisplayText => S["Submit Purchase Requisition"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var ids = await RequisitionIdsAsync(workflowContext);
        var id = ids.Count > 0 ? ids[0] : null;
        var result = await _requisitions.SubmitAsync(id);

        workflowContext.LastResult = result.Succeeded ? result.Requisition.ItemId : string.Join(" ", result.Errors);

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Turns submitted requisitions into draft purchase orders, one per supplier; with no ids, every submitted one.
/// </summary>
public sealed class CreatePurchaseOrdersTask : ProcurementTaskActivity<CreatePurchaseOrdersTask>
{
    private readonly IPurchaseRequisitionService _requisitions;
    private readonly PurchaseRequisitionStore _store;

    public CreatePurchaseOrdersTask(IPurchaseRequisitionService requisitions, PurchaseRequisitionStore store, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CreatePurchaseOrdersTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _requisitions = requisitions;
        _store = store;
    }

    public override LocalizedString DisplayText => S["Create Purchase Orders From Requisitions"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Nothing"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var ids = await RequisitionIdsAsync(workflowContext);

        if (ids.Count == 0)
        {
            ids = [.. (await _store.ListByStatusAsync(PurchaseRequisitionStatus.Submitted, 500)).Select(requisition => requisition.ItemId)];
        }

        var result = await _requisitions.CreatePurchaseOrdersAsync(ids, new StockActor(null, S["Workflow"].Value));

        workflowContext.LastResult = result.PurchaseOrders.Select(order => order.ItemId).ToArray();

        return Outcome(result.PurchaseOrders.Count > 0 ? "Done" : "Nothing");
    }
}

/// <summary>
/// Delivers what a requisition holds for its demand, for items that aren't serialized (serialized ones need their
/// serial numbers, given on the requisition's page).
/// </summary>
public sealed class DeliverPurchaseRequisitionTask : ProcurementTaskActivity<DeliverPurchaseRequisitionTask>
{
    private readonly IServiceProvider _serviceProvider;

    public DeliverPurchaseRequisitionTask(IServiceProvider serviceProvider, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<DeliverPurchaseRequisitionTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _serviceProvider = serviceProvider;
    }

    public override LocalizedString DisplayText => S["Deliver Purchase Requisition"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var ids = await RequisitionIdsAsync(workflowContext);
        var id = ids.Count > 0 ? ids[0] : null;

        if (_serviceProvider.GetService<IPurchaseRequisitionDelivery>() is not { } delivery || string.IsNullOrEmpty(id))
        {
            return Outcome("Refused");
        }

        var result = await delivery.DeliverAsync(id, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), new StockActor(null, S["Workflow"].Value));

        workflowContext.LastResult = result.Errors.Count == 0 ? result.Delivered : string.Join(" ", result.Errors);

        return Outcome(result.Errors.Count == 0 && result.Delivered > 0 ? "Done" : "Refused");
    }
}

/// <summary>
/// Shows a procurement event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ProcurementEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ProcurementEventActivity
{
}

/// <summary>
/// The settings of a procurement task.
/// </summary>
public class ProcurementTaskViewModel
{
    /// <summary>
    /// Gets or sets the requisition's id, or ids separated by commas (Liquid).
    /// </summary>
    public string RequisitionId { get; set; }
}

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

/// <summary>
/// Starts the requisition events after a requisition is saved, deleted or moves status.
/// </summary>
internal sealed class PurchaseRequisitionWorkflowHandler : CatalogEntryHandlerBase<PurchaseRequisition>, IPurchaseRequisitionObserver
{
    public override Task CreatedAsync(CreatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionCreated, context.Model, previous: null);

    public override Task UpdatedAsync(UpdatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionUpdated, context.Model, previous: null);

    public override Task DeletedAsync(DeletedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionDeleted, context.Model, previous: null);

    public Task StatusChangedAsync(PurchaseRequisition requisition, PurchaseRequisitionStatus previous, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionStatusChanged, requisition, previous);
}

/// <summary>
/// Starts the requisition events after the unit of work commits.
/// </summary>
internal static class RequisitionWorkflowEvents
{
    public static Task TriggerAsync(string name, PurchaseRequisition requisition, PurchaseRequisitionStatus? previous)
    {
        var input = new Dictionary<string, object>
        {
            ["RequisitionId"] = requisition.ItemId,
            ["Number"] = requisition.Number,
            ["Title"] = requisition.Title,
            ["Status"] = requisition.Status.ToString(),
            ["PreviousStatus"] = previous?.ToString(),
            ["Demand"] = requisition.Demand.IsEmpty ? null : requisition.Demand.ToString(),
            ["AccountId"] = requisition.AccountId,
            ["Currency"] = requisition.Currency,
            ["Total"] = requisition.Total.ToString(CultureInfo.InvariantCulture),
            ["PurchaseOrderIds"] = requisition.Lines.Select(line => line.PurchaseOrderId).Where(id => id is not null).Distinct(StringComparer.Ordinal).ToArray(),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, requisition.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes a procurement event to CrestApps Recipes.
/// </summary>
internal abstract class ProcurementEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected const string RequisitionInput = "Input: RequisitionId, Number, Title, Status, PreviousStatus, Demand, AccountId, Currency, Total and PurchaseOrderIds.";

    protected override string Category => "Procurement";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class PurchaseRequisitionCreatedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionCreated;

    protected override string DisplayText => "Purchase Requisition Created";

    protected override string Description => "Starts when a purchase requisition is created. " + RequisitionInput;
}

internal sealed class PurchaseRequisitionUpdatedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionUpdated;

    protected override string DisplayText => "Purchase Requisition Updated";

    protected override string Description => "Starts when a purchase requisition is changed. " + RequisitionInput;
}

internal sealed class PurchaseRequisitionDeletedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionDeleted;

    protected override string DisplayText => "Purchase Requisition Deleted";

    protected override string Description => "Starts when a draft purchase requisition is deleted. " + RequisitionInput;
}

internal sealed class PurchaseRequisitionStatusChangedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionStatusChanged;

    protected override string DisplayText => "Purchase Requisition Status Changed";

    protected override string Description => "Starts when a purchase requisition is submitted, ordered, received, delivered or canceled. " + RequisitionInput;
}

/// <summary>
/// Describes a procurement task to CrestApps Recipes.
/// </summary>
internal abstract class ProcurementTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Procurement";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("RequisitionId", WorkflowActivitySchemaBuilders.String("The requisition's id, or ids separated by commas. A plain string that supports Liquid."));
    }
}

internal sealed class SubmitPurchaseRequisitionTaskSchema : ProcurementTaskSchema
{
    public override string Name => nameof(SubmitPurchaseRequisitionTask);

    protected override string DisplayText => "Submit Purchase Requisition";

    protected override string Description => "Sends a draft purchase requisition with lines to purchasing.";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];
}

internal sealed class CreatePurchaseOrdersTaskSchema : ProcurementTaskSchema
{
    public override string Name => nameof(CreatePurchaseOrdersTask);

    protected override string DisplayText => "Create Purchase Orders From Requisitions";

    protected override string Description => "Turns the units still to order of submitted purchase requisitions into draft purchase orders, one per supplier; with no ids, every submitted requisition.";

    protected override IEnumerable<string> Outcomes => ["Done", "Nothing"];
}

internal sealed class DeliverPurchaseRequisitionTaskSchema : ProcurementTaskSchema
{
    public override string Name => nameof(DeliverPurchaseRequisitionTask);

    protected override string DisplayText => "Deliver Purchase Requisition";

    protected override string Description => "Delivers the units a purchase requisition holds for its demand, for items that are not serialized.";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];
}
