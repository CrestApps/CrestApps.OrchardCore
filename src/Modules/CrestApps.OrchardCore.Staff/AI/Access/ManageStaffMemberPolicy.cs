using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Staff.AI.Access;

/// <summary>
/// Checks who may add, change and terminate a staff member, as the staff editor does: whoever manages the person. Changing the
/// date of birth also needs the permission to view sensitive staff data, and people are added only to teams the caller manages.
/// </summary>
internal sealed class ManageStaffMemberPolicy : AIToolPermissionPolicy
{
    private readonly IStaffScopeService _scopeService;
    private readonly IStaffMemberManager _staffManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManageStaffMemberPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which staff a user manages.</param>
    /// <param name="staffManager">The staff members.</param>
    public ManageStaffMemberPolicy(
        IAuthorizationService authorizationService,
        IStaffScopeService scopeService,
        IStaffMemberManager staffManager)
        : base(authorizationService)
    {
        _scopeService = scopeService;
        _staffManager = staffManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => StaffPermissions.ManageOwnStaff;

    /// <summary>
    /// Determines whether a user may pick the tools: whoever manages somebody. Other modules can let their managers manage
    /// staff too, so the staff scope decides and not the permission alone.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick them.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return !(await _scopeService.GetScopeAsync(user)).IsEmpty;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var scope = await _scopeService.GetScopeAsync(context.User, cancellationToken);

        if (scope.IsEmpty)
        {
            return AIToolAccessDecision.Refuse();
        }

        return context.ToolName == TerminateStaffMemberTool.TheName
            ? await AuthorizeTerminationAsync(context, scope, cancellationToken)
            : await AuthorizeSaveAsync(context, scope, cancellationToken);
    }

    private async Task<AIToolAccessDecision> AuthorizeTerminationAsync(AIToolAccessContext context, StaffScope scope, CancellationToken cancellationToken)
    {
        if (scope.All)
        {
            return AIToolAccessDecision.Allow();
        }

        var (staff, _) = await TerminateStaffMemberTool.FindStaffToTerminateAsync(context.Arguments, context.Services, cancellationToken);

        return staff is not null && await _scopeService.CanManageAsync(context.User, staff, cancellationToken)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Nothing was changed: the current user manages nobody with that id, e-mail address or employee number, and a name is not enough to end someone's employment. Give the staffMemberId of one of the people they manage.");
    }

    private async Task<AIToolAccessDecision> AuthorizeSaveAsync(AIToolAccessContext context, StaffScope scope, CancellationToken cancellationToken)
    {
        StaffMember staff = null;

        if (StaffManagementAIToolBase.ReadString(context.Arguments, "staffMemberId") is { } staffMemberId)
        {
            staff = await _staffManager.FindByIdAsync(staffMemberId, cancellationToken);

            // Whoever manages everyone may hear that nobody has that ID.
            if (!scope.All && (staff is null || !await _scopeService.CanManageAsync(context.User, staff, cancellationToken)))
            {
                return AIToolAccessDecision.Refuse($"Nothing was saved: the current user manages nobody with the staffMemberId '{staffMemberId}'. Use getStaffMember to find the right person, or leave staffMemberId out to add one.");
            }
        }

        if (StaffManagementAIToolBase.Has(context.Arguments, "dateOfBirth") &&
            !await AuthorizationService.AuthorizeAsync(context.User, StaffPermissions.ViewSensitiveStaffData))
        {
            return AIToolAccessDecision.Refuse("Nothing was saved: changing the date of birth needs the permission to view sensitive staff data. Leave dateOfBirth out.");
        }

        if (!scope.All && StaffManagementAIToolBase.Has(context.Arguments, "teamMemberships"))
        {
            // The tool itself refuses memberships it can't read.
            var (memberships, _) = SaveStaffMemberTool.ReadMemberships(context.Arguments);

            if (StaffTeamMemberships.AddsTeamOutsideScope(scope, staff ?? new StaffMember(), memberships))
            {
                return AIToolAccessDecision.Refuse("Nothing was saved: the current user can only add people to the teams they manage.");
            }
        }

        return AIToolAccessDecision.Allow();
    }
}
