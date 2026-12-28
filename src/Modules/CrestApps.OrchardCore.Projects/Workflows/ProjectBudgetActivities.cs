using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts once when a project's actuals reach a share of its budget. Input: ProjectId, Number, Name, Percent.</summary>
public sealed class BudgetThresholdReachedEvent(IStringLocalizer<BudgetThresholdReachedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BudgetThresholdReachedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Budget Threshold Reached"];
}

/// <summary>Starts when a baseline of a project is captured. Input: ProjectId, Number, Name, BaselineId, BaselineName.</summary>
public sealed class BaselineCapturedEvent(IStringLocalizer<BaselineCapturedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BaselineCapturedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Baseline Captured"];
}

/// <summary>Starts when a change order is added, changed, moves on its life cycle or is removed. Input: ProjectId, ChangeOrderId, Number, Title, Status, Change.</summary>
public sealed class ChangeOrderChangedEvent(IStringLocalizer<ChangeOrderChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ChangeOrderChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Order Changed"];
}

/// <summary>Starts when a change order is approved and added to its project's budget. Input: ProjectId, ChangeOrderId, Number, Title, DecidedBy.</summary>
public sealed class ChangeOrderApprovedEvent(IStringLocalizer<ChangeOrderApprovedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ChangeOrderApprovedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Order Approved"];
}

/// <summary>
/// Captures a baseline of a project.
/// </summary>
public sealed class CaptureBaselineTask : ProjectsTaskActivity<CaptureBaselineTask>
{
    private readonly ProjectStore _projects;
    private readonly IProjectService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="CaptureBaselineTask"/> class.
    /// </summary>
    public CaptureBaselineTask(ProjectStore projects, IProjectService service, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CaptureBaselineTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _projects = projects;
        _service = service;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Capture Baseline"];

    /// <summary>Gets or sets the project, by id or number (Liquid).</summary>
    public string Project
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the baseline's name (Liquid).</summary>
    public string Title
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await _projects.FindByKeyAsync(await EvaluateAsync(Project, workflowContext)) is not { } project)
        {
            return Outcome("NotFound");
        }

        var result = await _service.CaptureBaselineAsync(project.ItemId, await EvaluateAsync(Title, workflowContext), "Workflow");

        workflowContext.LastResult = result.Value?.Baselines?.LastOrDefault()?.Id;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Submits a draft change order for approval.
/// </summary>
public sealed class SubmitChangeOrderTask : ProjectsTaskActivity<SubmitChangeOrderTask>
{
    private readonly ChangeOrderStore _changeOrders;
    private readonly IChangeOrderService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubmitChangeOrderTask"/> class.
    /// </summary>
    public SubmitChangeOrderTask(ChangeOrderStore changeOrders, IChangeOrderService service, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SubmitChangeOrderTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _changeOrders = changeOrders;
        _service = service;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Submit Change Order"];

    /// <summary>Gets or sets the change order, by id (Liquid).</summary>
    public string ChangeOrder
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(ChangeOrder, workflowContext);

        if (string.IsNullOrEmpty(key) || await _changeOrders.FindByIdAsync(key) is not { } changeOrder)
        {
            return Outcome("NotFound");
        }

        var result = await _service.SubmitAsync(changeOrder.ItemId, null);

        workflowContext.LastResult = changeOrder.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Approves or rejects a submitted change order.
/// </summary>
public sealed class DecideChangeOrderTask : ProjectsTaskActivity<DecideChangeOrderTask>
{
    private readonly ChangeOrderStore _changeOrders;
    private readonly IChangeOrderService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="DecideChangeOrderTask"/> class.
    /// </summary>
    public DecideChangeOrderTask(ChangeOrderStore changeOrders, IChangeOrderService service, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<DecideChangeOrderTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _changeOrders = changeOrders;
        _service = service;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Decide Change Order"];

    /// <summary>Gets or sets the change order, by id (Liquid).</summary>
    public string ChangeOrder
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the decision: Approved or Rejected (Liquid).</summary>
    public string Status
    {
        get => GetProperty(() => "Approved");
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the note kept with the decision (Liquid).</summary>
    public string Reason
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(ChangeOrder, workflowContext);

        if (string.IsNullOrEmpty(key) || await _changeOrders.FindByIdAsync(key) is not { } changeOrder)
        {
            return Outcome("NotFound");
        }

        var reject = string.Equals(await EvaluateAsync(Status, workflowContext), nameof(ChangeOrderStatus.Rejected), StringComparison.OrdinalIgnoreCase);
        var note = await EvaluateAsync(Reason, workflowContext);
        var result = reject
            ? await _service.RejectAsync(changeOrder.ItemId, null, "Workflow", note)
            : await _service.ApproveAsync(changeOrder.ItemId, null, "Workflow", note);

        workflowContext.LastResult = changeOrder.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Starts <see cref="ChangeOrderChangedEvent"/> after a change order is saved or removed.
/// </summary>
internal sealed class ChangeOrderWorkflowHandler : CatalogEntryHandlerBase<ChangeOrder>
{
    public override Task CreatedAsync(CreatedContext<ChangeOrder> context, CancellationToken cancellationToken = default)
        => ProjectBudgetWorkflowInput.Changed(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ChangeOrder> context, CancellationToken cancellationToken = default)
        => ProjectBudgetWorkflowInput.Changed(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ChangeOrder> context, CancellationToken cancellationToken = default)
        => ProjectBudgetWorkflowInput.Changed(context.Model, "Deleted");
}

/// <summary>
/// Starts the budget, baseline and change order events once each change is saved. Amounts are never in the input.
/// </summary>
internal sealed class ProjectBudgetWorkflowObserver : IProjectObserver
{
    public Task OnBudgetThresholdReachedAsync(Project project, int percent, ProjectBudgetSummary summary, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["Percent"] = percent;
        ProjectsWorkflowTrigger.Trigger(nameof(BudgetThresholdReachedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnBaselineCapturedAsync(Project project, ProjectBaseline baseline, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["BaselineId"] = baseline.Id;
        input["BaselineName"] = baseline.Name;
        ProjectsWorkflowTrigger.Trigger(nameof(BaselineCapturedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
    {
        if (changeOrder.Status == ChangeOrderStatus.Applied)
        {
            ProjectsWorkflowTrigger.Trigger(nameof(ChangeOrderApprovedEvent), new Dictionary<string, object>
            {
                ["ProjectId"] = changeOrder.ProjectId,
                ["ChangeOrderId"] = changeOrder.ItemId,
                ["Number"] = changeOrder.Number,
                ["Title"] = changeOrder.Title,
                ["DecidedBy"] = changeOrder.DecidedBy,
            }, changeOrder.ItemId);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// The input of the change order events.
/// </summary>
internal static class ProjectBudgetWorkflowInput
{
    public static Task Changed(ChangeOrder changeOrder, string change)
    {
        ProjectsWorkflowTrigger.Trigger(nameof(ChangeOrderChangedEvent), new Dictionary<string, object>
        {
            ["ProjectId"] = changeOrder.ProjectId,
            ["ChangeOrderId"] = changeOrder.ItemId,
            ["Number"] = changeOrder.Number,
            ["Title"] = changeOrder.Title,
            ["Status"] = changeOrder.Status.ToString(),
            ["Change"] = change,
        }, changeOrder.ItemId);

        return Task.CompletedTask;
    }
}

internal sealed class BudgetThresholdReachedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(BudgetThresholdReachedEvent);

    protected override string DisplayText => "Budget Threshold Reached";

    protected override string Description => "Starts once when a project's actuals reach a share of its budget. Input: ProjectId, Number, Name, ManagerUserId and Percent.";
}

internal sealed class BaselineCapturedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(BaselineCapturedEvent);

    protected override string DisplayText => "Baseline Captured";

    protected override string Description => "Starts when a baseline of a project is captured. Input: ProjectId, Number, Name, BaselineId and BaselineName.";
}

internal sealed class ChangeOrderChangedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ChangeOrderChangedEvent);

    protected override string DisplayText => "Change Order Changed";

    protected override string Description => "Starts when a change order is added, changed, moves on its life cycle or is removed. Input: ProjectId, ChangeOrderId, Number, Title, Status and Change (Created, Updated or Deleted).";
}

internal sealed class ChangeOrderApprovedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ChangeOrderApprovedEvent);

    protected override string DisplayText => "Change Order Approved";

    protected override string Description => "Starts when a change order is approved and added to its project's budget. Input: ProjectId, ChangeOrderId, Number, Title and DecidedBy.";
}

internal sealed class CaptureBaselineTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(CaptureBaselineTask);

    protected override string DisplayText => "Capture Baseline";

    protected override string Description => "Captures a baseline of a project's schedule, effort and budget; a project keeps at most 10.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Project", Text("The project, by id or number."));
        yield return ("Title", Text("The baseline's name; numbered when empty."));
    }
}

internal sealed class SubmitChangeOrderTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(SubmitChangeOrderTask);

    protected override string DisplayText => "Submit Change Order";

    protected override string Description => "Submits a draft change order for approval.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ChangeOrder", Text("The change order, by id."));
    }
}

internal sealed class DecideChangeOrderTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(DecideChangeOrderTask);

    protected override string DisplayText => "Decide Change Order";

    protected override string Description => "Approves a submitted change order, adding its budget line to the project, or rejects it.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ChangeOrder", Text("The change order, by id."));
        yield return ("Status", Text("Approved or Rejected."));
        yield return ("Reason", Text("The note kept with the decision."));
    }
}
