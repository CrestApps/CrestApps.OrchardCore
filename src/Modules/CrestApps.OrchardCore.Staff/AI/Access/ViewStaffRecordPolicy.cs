using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Staff.AI.Access;

/// <summary>
/// Checks who may read the full record of a staff member: whoever may open their profile (those who may view staff, the
/// people who manage the person, and the person themselves). The record holds the date of birth and the pay, so when the person
/// has them the caller also needs the permissions that show those on the staff pages.
/// </summary>
internal sealed class ViewStaffRecordPolicy : AIToolRecordPolicy<StaffMember>
{
    private readonly IStaffScopeService _scopeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewStaffRecordPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which staff a user manages.</param>
    public ViewStaffRecordPolicy(
        IAuthorizationService authorizationService,
        IStaffScopeService scopeService)
        : base(authorizationService)
    {
        _scopeService = scopeService;
    }

    /// <inheritdoc/>
    public override Permission Permission => StaffPermissions.ViewStaff;

    /// <summary>
    /// Determines whether a user may pick the tool: whoever may view staff or their own staff profile, or manages somebody.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, StaffPermissions.ViewOwnStaffProfile) ||
            !(await _scopeService.GetScopeAsync(user)).IsEmpty;
    }

    /// <inheritdoc/>
    protected override async ValueTask<StaffMember> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var (staff, _) = await StaffManagementAIToolBase.FindStaffAsync(context.Arguments, context.Services, cancellationToken);

        return staff;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, StaffMember record)
    {
        return await CanOpenProfileAsync(context.User, record) &&
            (record.DateOfBirth is null || await AuthorizationService.AuthorizeAsync(context.User, StaffPermissions.ViewSensitiveStaffData)) &&
            (!HasPay(record) || await AuthorizationService.AuthorizeAsync(context.User, StaffPermissions.ManageStaffPay));
    }

    /// <summary>
    /// Determines whether the call may run when no single person was found. The tool then only says that nobody matches, or
    /// names the people who do, which is for those who may view staff.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns><see langword="true"/> when the caller may view staff.</returns>
    protected override Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        return AuthorizationService.AuthorizeAsync(context.User, Permission);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return "The current user may read no such staff record. Give the staffMemberId, the employeeNumber or the full name of one person. A record with a date of birth or pay also needs the permissions to view sensitive staff data and to manage staff pay rates. Use staffFind for names, job titles, teams and managers.";
    }

    private async Task<bool> CanOpenProfileAsync(ClaimsPrincipal user, StaffMember staff)
    {
        return (!string.IsNullOrEmpty(staff.UserId) && staff.UserId == user.FindFirstValue(ClaimTypes.NameIdentifier)) ||
            await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await _scopeService.CanManageAsync(user, staff);
    }

    private static bool HasPay(StaffMember staff)
    {
        return staff.TryGet<StaffPayRates>(out var rates) && rates is not null;
    }
}
