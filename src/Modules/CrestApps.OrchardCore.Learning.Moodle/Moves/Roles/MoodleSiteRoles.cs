using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Roles;
using OrchardCore.Security;
using OrchardCore.Security.Services;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// Puts people in roles of the site, as far as the person who runs the move may do that by hand.
/// </summary>
internal sealed class MoodleSiteRoles
{
    private readonly UserManager<IUser> _userManager;
    private readonly IRoleService _roleService;
    private readonly IRoleGrantPolicy _policy;
    private readonly ISystemRoleProvider _systemRoles;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _services;
    private readonly Dictionary<string, string> _refusals = new(StringComparer.OrdinalIgnoreCase);

    private ClaimsPrincipal _runner;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSiteRoles"/> class.
    /// </summary>
    /// <param name="userManager">The user manager.</param>
    /// <param name="roleService">The roles.</param>
    /// <param name="policy">Says which roles may be given on somebody's behalf.</param>
    /// <param name="systemRoles">Knows the role of administrators.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="services">The services the person who runs the move is read with.</param>
    public MoodleSiteRoles(
        UserManager<IUser> userManager,
        IRoleService roleService,
        IRoleGrantPolicy policy,
        ISystemRoleProvider systemRoles,
        IAuthorizationService authorizationService,
        IServiceProvider services)
    {
        _userManager = userManager;
        _roleService = roleService;
        _policy = policy;
        _systemRoles = systemRoles;
        _authorizationService = authorizationService;
        _services = services;
    }

    /// <summary>
    /// Gets the role of administrators.
    /// </summary>
    public string AdministratorRole
        => _systemRoles.GetAdminRole().RoleName;

    /// <summary>
    /// Lists the roles a role of Moodle can become, which never holds the one of administrators.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The names, each with whether it leads to the administration of the site.</returns>
    public async Task<IReadOnlyList<(string Name, bool IsCritical)>> ListAsync(CancellationToken cancellationToken)
    {
        var roles = new List<(string, bool)>();

        foreach (var role in (await _roleService.GetRolesAsync()).Select(role => role.RoleName).Order(StringComparer.CurrentCultureIgnoreCase))
        {
            if (await _policy.IsGrantableAsync(role, cancellationToken))
            {
                roles.Add((role, await _policy.IsSecurityCriticalAsync(role, cancellationToken)));
            }
        }

        return roles;
    }

    /// <summary>
    /// Plans to give a person a role.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="plan">The plan to settle.</param>
    /// <param name="entry">What an earlier run wrote down, or <see langword="null"/>.</param>
    /// <param name="user">The user, empty when it is still to be made.</param>
    /// <param name="role">The name of the role.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task PlanAsync(MoodleCarryContext context, MoodleCarryPlan plan, ImportLedgerEntry entry, RecordRef user, string role, CancellationToken cancellationToken)
    {
        if (await FindRefusalAsync(context, role, cancellationToken) is { Length: > 0 } refusal)
        {
            plan.Skip(refusal, role);

            return;
        }

        plan.SourceHash = MoodleHash.Of(user.Id, role);

        if (user.IsEmpty)
        {
            plan.Settle(ImportOutcome.Created);

            return;
        }

        plan.Target = user;

        var hasRole = await _userManager.FindByIdAsync(user.Id) is { } found && await _userManager.IsInRoleAsync(found, role);

        if (entry is { Target.IsEmpty: false } && entry.SourceHash == plan.SourceHash)
        {
            // Somebody took the role away here, and it stays away.
            plan.TargetVersion = entry.TargetVersion;
            plan.Settle(hasRole ? ImportOutcome.Unchanged : ImportOutcome.Conflict, hasRole ? null : MoodleReasons.DeletedHere);

            return;
        }

        // Another answer than before: the role the move gave goes, one the person had before stays.
        var before = entry?.TargetVersion;

        if (hasRole && before is null)
        {
            plan.Settle(ImportOutcome.Matched);

            return;
        }

        plan.State = new MoodleSiteRoleChange(role, before);
        plan.TargetVersion = role;
        plan.Settle(before is null ? ImportOutcome.Created : ImportOutcome.Updated);
    }

    /// <summary>
    /// Gives the role that was planned.
    /// </summary>
    /// <param name="plan">The plan.</param>
    public async Task CarryAsync(MoodleCarryPlan plan)
    {
        if (!plan.IsWrite || plan.State is not MoodleSiteRoleChange change)
        {
            return;
        }

        if (await _userManager.FindByIdAsync(plan.Target.Id) is not { } user)
        {
            plan.Fail(MoodleReasons.PersonNotBrought);

            return;
        }

        if (change.Before is not null && change.Before != change.Role && await _userManager.IsInRoleAsync(user, change.Before))
        {
            await _userManager.RemoveFromRoleAsync(user, change.Before);
        }

        if (!await _userManager.IsInRoleAsync(user, change.Role) && await _userManager.AddToRoleAsync(user, change.Role) is { Succeeded: false } result)
        {
            plan.Fail(MoodleReasons.UserRefused, string.Join(' ', result.Errors.Select(error => error.Description)));
        }
    }

    // Why a role cannot be given, or an empty text. The person who runs the move gives no role they could not give by hand.
    private async Task<string> FindRefusalAsync(MoodleCarryContext context, string role, CancellationToken cancellationToken)
    {
        if (_refusals.TryGetValue(role, out var refusal))
        {
            return refusal;
        }

        refusal = string.Empty;

        if (!(await _roleService.GetRolesAsync()).Any(known => string.Equals(known.RoleName, role, StringComparison.OrdinalIgnoreCase)) ||
            (!string.Equals(role, AdministratorRole, StringComparison.OrdinalIgnoreCase) && !await _policy.IsGrantableAsync(role, cancellationToken)))
        {
            refusal = MoodleReasons.RoleMissing;
        }
        else
        {
            _runner ??= await LearningUserPrincipals.CreateAsync(_services, context.Run.UserId);

            if (_runner is null || !await _authorizationService.AuthorizeAsync(_runner, UsersPermissions.CreateAssignRoleToUsersPermission(role)))
            {
                refusal = MoodleReasons.RoleNotAllowed;
            }
        }

        return _refusals[role] = refusal;
    }
}
