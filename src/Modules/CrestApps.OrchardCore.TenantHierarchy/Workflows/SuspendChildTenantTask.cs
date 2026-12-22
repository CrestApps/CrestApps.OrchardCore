using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// Makes sure child tenants are suspended, so neither their users nor their visitors can open them. Their data stays.
/// </summary>
public sealed class SuspendChildTenantTask : ChildTenantStateTaskActivity<SuspendChildTenantTask>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SuspendChildTenantTask"/> class.
    /// </summary>
    /// <param name="childTenants">The service that changes child tenants for automations.</param>
    /// <param name="ownerService">The service that reads the records child tenants belong to.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="expressionEvaluator">The evaluator of the Liquid fields.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SuspendChildTenantTask(
        ChildTenantAutomationService childTenants,
        ChildTenantOwnerService ownerService,
        ITenantHierarchyBroker broker,
        IWorkflowExpressionEvaluator expressionEvaluator,
        ILogger<SuspendChildTenantTask> logger,
        IStringLocalizer<SuspendChildTenantTask> stringLocalizer)
        : base(childTenants, ownerService, broker, expressionEvaluator, logger, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Suspend Child Tenant"];

    /// <inheritdoc/>
    protected override Task<ChildTenantChanges> ChangeAsync(ChildTenantTarget target, HierarchyActor actor)
        => ChildTenants.SuspendAsync(target, actor);
}
