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
/// more than one child tenant fails the task until it is told to change all of them, so it never picks one.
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
    /// Gets or sets a value indicating whether every child tenant of the owner is changed when it has more than one.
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
    /// <param name="actor">The workflow.</param>
    protected abstract Task<ChildTenantChanges> ChangeAsync(ChildTenantTarget target, HierarchyActor actor);

    /// <inheritdoc/>
    protected override async Task<Dictionary<string, object>> RunAsync(RecordRef owner, WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var tenantName = await EvaluateAsync(TenantName, workflowContext);

        // A name whose Liquid gives nothing must not fall back to every child tenant of the owner.
        if (tenantName is null && !string.IsNullOrWhiteSpace(TenantName))
        {
            return Fail(S["The child tenant field gives no name."]);
        }

        var changes = await ChangeAsync(new ChildTenantTarget(tenantName, owner, AllOfOwner), GetActor(workflowContext));
        var output = Describe(changes.GetError());
        var items = new List<object>();

        foreach (var change in changes.Items)
        {
            var item = Describe(change.Result.Error);
            item["Changed"] = change.Changed;
            await DescribeAsync(item, change.Entry);
            items.Add(item);
        }

        output["Changed"] = changes.Items.Any(change => change.Changed);
        output["ChildTenants"] = items;

        return output;
    }
}
