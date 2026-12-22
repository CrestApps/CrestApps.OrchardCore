using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// A workflow task that suspends or resumes the child tenant it names, or the child tenants of an owner. An owner with
/// more than one child tenant that can change fails the task until it is told to change all of them, so it never picks one.
/// </summary>
/// <typeparam name="TActivity">The task type.</typeparam>
public abstract class ChildTenantStateTaskActivity<TActivity> : ChildTenantTaskActivity<TActivity>
    where TActivity : ITask
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantStateTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="childTenants">The service that changes child tenants for automations.</param>
    /// <param name="ownerService">The service that reads the records child tenants belong to.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="expressionEvaluator">The evaluator of the Liquid fields.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ChildTenantStateTaskActivity(
        ChildTenantAutomationService childTenants,
        ChildTenantOwnerService ownerService,
        ITenantHierarchyBroker broker,
        IWorkflowExpressionEvaluator expressionEvaluator,
        ILogger logger,
        IStringLocalizer stringLocalizer)
        : base(childTenants, ownerService, broker, expressionEvaluator, logger, stringLocalizer)
    {
    }

    /// <summary>
    /// Gets or sets the tenant name or the address (slug) of the child tenant, a Liquid expression.
    /// </summary>
    public string TenantName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether every child tenant of the owner is changed when more than one can be.
    /// </summary>
    public bool AllOfOwner
    {
        get => GetProperty<bool>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Makes sure the child tenants are in the state of the task.
    /// </summary>
    /// <param name="target">The child tenants.</param>
    /// <param name="actor">Who the activity log records the changes for.</param>
    /// <param name="workflowContext">The workflow.</param>
    protected abstract Task<ChildTenantChanges> ChangeAsync(ChildTenantTarget target, HierarchyActor actor, WorkflowExecutionContext workflowContext);

    /// <inheritdoc/>
    protected override async Task<Dictionary<string, object>> RunAsync(RecordRef owner, WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var tenantName = await EvaluateAsync(TenantName, workflowContext);

        // A name whose Liquid gives nothing must not fall back to every child tenant of the owner.
        if (tenantName is null && !string.IsNullOrWhiteSpace(TenantName))
        {
            return Fail(S["The child tenant field gives no name."]);
        }

        var changes = await ChangeAsync(new ChildTenantTarget(tenantName, owner, AllOfOwner), GetActor(workflowContext), workflowContext);
        var output = Describe(changes.GetError(), changes.IsBusy);

        output["Changed"] = changes.Items.Any(change => change.Changed);
        output["ChildTenants"] = await DescribeAsync(changes.Items);
        output["Skipped"] = await DescribeAsync(changes.Skipped);

        return output;
    }

    private async Task<List<object>> DescribeAsync(IReadOnlyList<ChildTenantChange> changes)
    {
        var items = new List<object>();

        foreach (var change in changes)
        {
            var item = Describe(change.Result.Error, change.Result.IsBusy);
            item["Changed"] = change.Changed;
            await DescribeAsync(item, change.Entry);

            // Who suspended it and why, also for one that was resumed just now.
            var isHeld = change.Suspension?.HeldUtc is not null;
            item["SuspendedBy"] = isHeld ? change.Suspension.HeldByName : change.Suspension?.ByName;
            item["SuspensionReason"] = isHeld ? change.Suspension.HoldReason ?? change.Suspension.Reason : change.Suspension?.Reason;
            item["SuspendedByPerson"] = change.Suspension?.CanBeLiftedByAutomation == false;
            items.Add(item);
        }

        return items;
    }
}
