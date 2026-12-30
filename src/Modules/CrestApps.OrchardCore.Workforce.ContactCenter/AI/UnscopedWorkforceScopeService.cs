using System.Security.Claims;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Workforce.Services;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.AI;

/// <summary>
/// The workforce scope the AI tools work in: every team and worker. The tools do not check permissions, so they are not
/// held to the teams the caller manages; access is governed by who may use the AI profile that includes the tool.
/// </summary>
internal sealed class UnscopedWorkforceScopeService : IWorkforceScopeService
{
    /// <summary>
    /// The shared instance.
    /// </summary>
    public static readonly UnscopedWorkforceScopeService Instance = new();

    /// <inheritdoc />
    public Task<WorkforceScope> GetManagedScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(WorkforceScope.Everything);

    /// <inheritdoc />
    public Task<bool> ManagesWorkerAsync(ClaimsPrincipal user, StaffMember worker, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    /// <inheritdoc />
    // Only reading is unscoped: a decision on someone's records asks the real service.
    public Task<bool> CanDecideForWorkerAsync(ClaimsPrincipal user, string workerId, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}
