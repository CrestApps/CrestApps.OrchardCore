using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// Checks who may assign time-off policies to a worker, as the worker's time-off page does: it needs the permission to
/// manage time-off policies, whichever team the worker is in, and nobody assigns their own unless they may approve their
/// own records.
/// </summary>
internal sealed class WorkerTimeOffPoliciesPolicy : AIToolPermissionPolicy
{
    private readonly IWorkforceScopeService _scopeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkerTimeOffPoliciesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows whose records a user may decide.</param>
    public WorkerTimeOffPoliciesPolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService)
    {
        _scopeService = scopeService;
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkforcePermissions.ManageTimeOffPolicies;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // Without a worker the tool changes nothing: it only says so.
        var (worker, _) = await WorkforceAdminTools.FindWorkerAsync(context.Services, context.Arguments, cancellationToken);

        return worker is null || await _scopeService.CanDecideForWorkerAsync(context.User, worker.ItemId, cancellationToken)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse(WorkforceAdminTools.OwnRecord);
    }
}
