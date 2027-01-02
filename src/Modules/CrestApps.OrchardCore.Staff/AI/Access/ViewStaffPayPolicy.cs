using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Staff.AI.Access;

/// <summary>
/// Who may read what a staff member is paid: whoever may open the person's profile and manage staff pay, as the Pay card
/// requires. The registration adds the password (<c>ConfirmPasswordPolicy</c>).
/// </summary>
internal sealed class ViewStaffPayPolicy : AIToolRecordPolicy<StaffMember>
{
    private readonly IStaffScopeService _scopeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewStaffPayPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">Says whom a user manages.</param>
    public ViewStaffPayPolicy(
        IAuthorizationService authorizationService,
        IStaffScopeService scopeService)
        : base(authorizationService)
    {
        _scopeService = scopeService;
    }

    /// <inheritdoc/>
    public override Permission Permission => StaffPermissions.ManageStaffPay;

    /// <inheritdoc/>
    protected override async ValueTask<StaffMember> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var (staff, _) = await StaffManagementAIToolBase.FindStaffAsync(context.Arguments, context.Services, cancellationToken);

        return staff;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, StaffMember record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, Permission) &&
            ((!string.IsNullOrEmpty(record.UserId) && record.UserId == context.User.FindFirstValue(ClaimTypes.NameIdentifier)) ||
                await AuthorizationService.AuthorizeAsync(context.User, StaffPermissions.ViewStaff) ||
                await _scopeService.CanManageAsync(context.User, record));
    }

    /// <inheritdoc/>
    protected override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, Permission) &&
            await AuthorizationService.AuthorizeAsync(context.User, StaffPermissions.ViewStaff);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return "The current user may read the pay of no such staff member. Give the staffMemberId, the employeeNumber or the full name of one person. It needs the permission to manage staff pay rates.";
    }
}
