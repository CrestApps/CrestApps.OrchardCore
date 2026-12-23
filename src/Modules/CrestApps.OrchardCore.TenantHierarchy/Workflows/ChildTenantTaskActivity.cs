using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// A workflow task that makes sure of the state of child tenants of the current parent tenant. Its fields are Liquid
/// expressions. It ends with <c>Done</c>, with <c>Busy</c> when another run is changing the child tenant and the task can
/// be retried a moment later, or with <c>Failed</c>. The <c>Error</c> of its output holds the reason, and it can be
/// repeated. No password, token or connection string is ever part of the output.
/// </summary>
/// <typeparam name="TActivity">The task type.</typeparam>
public abstract class ChildTenantTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private const string DefaultOutputName = "ChildTenant";
    private const string ErrorKey = "Error";
    private const string BusyKey = "Busy";

    // The audit trail indexes the name of the actor in a column of 255 characters.
    private const int MaxWorkflowNameLength = 150;

    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;
    private readonly ChildTenantOwnerService _ownerService;
    private readonly ITenantHierarchyBroker _broker;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="childTenants">The service that changes child tenants for automations.</param>
    /// <param name="ownerService">The service that reads the records child tenants belong to.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="expressionEvaluator">The evaluator of the Liquid fields.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ChildTenantTaskActivity(
        ChildTenantAutomationService childTenants,
        ChildTenantOwnerService ownerService,
        ITenantHierarchyBroker broker,
        IWorkflowExpressionEvaluator expressionEvaluator,
        ILogger logger,
        IStringLocalizer stringLocalizer)
    {
        ChildTenants = childTenants;
        _ownerService = ownerService;
        _broker = broker;
        _expressionEvaluator = expressionEvaluator;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the service that changes child tenants for automations.
    /// </summary>
    protected ChildTenantAutomationService ChildTenants { get; }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Tenant hierarchy"];

    /// <summary>
    /// Gets or sets the record the child tenant belongs to, written as <c>Kind:Id</c>, a Liquid expression.
    /// </summary>
    public string Owner
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the name of the workflow output the task writes, read in Liquid as <c>Workflow.Output.Name</c>.
    /// </summary>
    public string OutputName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Busy"]), new Outcome(S["Failed"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        Dictionary<string, object> output;

        try
        {
            output = await ExecuteWithOwnerAsync(workflowContext, activityContext);
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            // The message of an exception can carry a connection string, so only the log has it, without its secrets.
            _logger.LogError("The workflow task '{Task}' failed: {Error}", Name, SecretRedactor.Describe(ex));
            output = Fail(S["An unexpected error occurred. The log has the details."]);
        }

        workflowContext.Output[string.IsNullOrWhiteSpace(OutputName) ? DefaultOutputName : OutputName.Trim()] = output;

        return Outcome(output[ErrorKey] is null
            ? "Done"
            : output[BusyKey] is true ? "Busy" : "Failed");
    }

    /// <summary>
    /// Runs the task.
    /// </summary>
    /// <param name="owner">The record of the owner field, or an empty reference when the field is empty.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <param name="activityContext">The activity.</param>
    /// <returns>The output, made with <see cref="Describe(string, bool)"/> or <see cref="Fail(string)"/>.</returns>
    protected abstract Task<Dictionary<string, object>> RunAsync(RecordRef owner, WorkflowExecutionContext workflowContext, ActivityContext activityContext);

    /// <summary>
    /// Evaluates a Liquid field.
    /// </summary>
    /// <param name="expression">The field.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The value, trimmed, or <see langword="null"/> when the field or its value is empty.</returns>
    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// Returns who the activity log records the changes of the task for: the workflow, not the user whose request
    /// happens to run it.
    /// </summary>
    /// <param name="workflowContext">The workflow.</param>
    protected HierarchyActor GetActor(WorkflowExecutionContext workflowContext)
    {
        ArgumentNullException.ThrowIfNull(workflowContext);

        var name = workflowContext.WorkflowType?.Name ?? string.Empty;

        if (name.Length > MaxWorkflowNameLength)
        {
            name = name.Substring(0, MaxWorkflowNameLength);
        }

        return new HierarchyActor(null, S["Workflow: {0}", name]);
    }

    /// <summary>
    /// Returns the start of an output.
    /// </summary>
    /// <param name="error">Why the task did not end well, or <see langword="null"/> when it did.</param>
    /// <param name="isBusy">Whether another run is changing the child tenant, so the task can be retried.</param>
    protected static Dictionary<string, object> Describe(string error, bool isBusy = false)
        => new(StringComparer.Ordinal) { [ErrorKey] = error, [BusyKey] = isBusy };

    /// <summary>
    /// Returns the output of a task that failed before it reached a child tenant.
    /// </summary>
    /// <param name="error">Why the task failed.</param>
    protected static Dictionary<string, object> Fail(string error)
        => Describe(error);

    /// <summary>
    /// Adds what a workflow may read of a child tenant to an output.
    /// </summary>
    /// <param name="output">The output.</param>
    /// <param name="entry">The registry entry.</param>
    protected async Task DescribeAsync(Dictionary<string, object> output, ChildTenantEntry entry)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(entry);

        // The entry is read again: suspending or resuming changed the live state.
        var info = await _broker.GetChildAsync(entry.EntryId);

        output["EntryId"] = entry.EntryId;
        output["TenantName"] = entry.TenantName;
        output["Name"] = entry.DisplayName;
        output["Slug"] = entry.Slug;
        output["Address"] = info?.Address;
        output["Status"] = (info?.Entry ?? entry).Status.ToString();
        output["State"] = info?.State.ToString();
        output["Owner"] = entry.Owner.IsEmpty ? null : entry.Owner.ToString();
    }

    private async Task<Dictionary<string, object>> ExecuteWithOwnerAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var owner = default(RecordRef);

        // An owner field whose Liquid gives nothing is a mistake in the workflow. Going on without the owner would
        // create a child tenant nobody can find by its owner.
        if (!string.IsNullOrWhiteSpace(Owner) && !_ownerService.TryRead(await EvaluateAsync(Owner, workflowContext), out owner))
        {
            return Fail(S["The owner field gives no record. Write its kind and ID, such as Content:4tav...."]);
        }

        return await RunAsync(owner, workflowContext, activityContext);
    }
}
