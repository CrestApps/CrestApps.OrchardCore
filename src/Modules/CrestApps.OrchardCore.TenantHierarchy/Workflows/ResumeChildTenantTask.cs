using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// Makes sure child tenants a workflow suspended are running again. Those a person suspended, or keeps suspended, stay
/// suspended unless <see cref="IncludeSuspendedByPerson"/> is on.
/// </summary>
public sealed class ResumeChildTenantTask : ChildTenantStateTaskActivity<ResumeChildTenantTask>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ResumeChildTenantTask"/> class.
    /// </summary>
    /// <param name="childTenants">The service that changes child tenants for automations.</param>
    /// <param name="ownerService">The service that reads the records child tenants belong to.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="expressionEvaluator">The evaluator of the Liquid fields.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ResumeChildTenantTask(
        IChildTenantProvisioner childTenants,
        ChildTenantOwnerService ownerService,
        ITenantHierarchyBroker broker,
        IWorkflowExpressionEvaluator expressionEvaluator,
        ILogger<ResumeChildTenantTask> logger,
        IStringLocalizer<ResumeChildTenantTask> stringLocalizer)
        : base(childTenants, ownerService, broker, expressionEvaluator, logger, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Resume Child Tenant"];

    /// <summary>
    /// Gets or sets a value indicating whether child tenants a person suspended are resumed too.
    /// </summary>
    public bool IncludeSuspendedByPerson
    {
        get => GetProperty<bool>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    protected override Task<ChildTenantChanges> ChangeAsync(ChildTenantTarget target, HierarchyActor actor, WorkflowExecutionContext workflowContext)
        => ChildTenants.EnsureResumedAsync(target, actor, IncludeSuspendedByPerson);
}
