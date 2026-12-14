using System.Security.Claims;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Works out whose plans a user may see from the Resource Planning permissions and the Staff scope: everybody with
/// <see cref="ResourcePlanningPermissions.ViewAllResourcePlans"/>; otherwise their own staff member and the people
/// <see cref="IStaffScopeService"/> says they manage (their reports and today's members of their teams).
/// </summary>
public sealed class DefaultResourcePlanningAccessService : IResourcePlanningAccessService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IStaffScopeService _staffScope;
    private readonly IStaffMemberManager _staff;
    private readonly IClock _clock;
    private readonly Dictionary<string, ResourcePlanScope> _scopes = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultResourcePlanningAccessService"/> class.
    /// </summary>
    public DefaultResourcePlanningAccessService(IAuthorizationService authorizationService, IStaffScopeService staffScope, IStaffMemberManager staff, IClock clock)
    {
        _authorizationService = authorizationService;
        _staffScope = staffScope;
        _staff = staff;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<ResourcePlanScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var key = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        if (_scopes.TryGetValue(key, out var cached))
        {
            return cached;
        }

        ResourcePlanScope scope = null;

        if (await _authorizationService.AuthorizeAsync(user, ResourcePlanningPermissions.ViewAllResourcePlans))
        {
            scope = new ResourcePlanScope { All = true };
        }
        else if (await _authorizationService.AuthorizeAsync(user, ResourcePlanningPermissions.ViewResourcePlans))
        {
            var staffScope = await _staffScope.GetScopeAsync(user, cancellationToken);

            if (staffScope.All)
            {
                scope = new ResourcePlanScope { All = true };
            }
            else
            {
                var ids = new HashSet<string>(staffScope.StaffMemberIds, StringComparer.Ordinal);
                var today = DateOnly.FromDateTime(_clock.UtcNow);

                foreach (var teamId in staffScope.TeamIds)
                {
                    foreach (var member in await _staff.ListByTeamAsync(teamId, today, cancellationToken))
                    {
                        ids.Add(member.ItemId);
                    }
                }

                if (!string.IsNullOrEmpty(key) && await _staff.FindByUserIdAsync(key, cancellationToken) is { } self)
                {
                    ids.Add(self.ItemId);
                }

                scope = new ResourcePlanScope { StaffMemberIds = ids };
            }
        }

        _scopes[key] = scope;

        return scope;
    }

    /// <inheritdoc/>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, string staffMemberId, CancellationToken cancellationToken = default)
        => user is not null
            && await _authorizationService.AuthorizeAsync(user, ResourcePlanningPermissions.ManageAllocations)
            && await GetScopeAsync(user, cancellationToken) is { } scope
            && scope.Allows(staffMemberId);
}
