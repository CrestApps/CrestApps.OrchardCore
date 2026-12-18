using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.TimeTracker.AI.Access;

/// <summary>
/// Checks who may see and clock their own time. Where Time Tracker keeps it, that is whoever may track their own time, as on
/// the My Time page. Where the Workforce time clock keeps it, its worker sees their state, and punches with the permissions
/// the My Work page asks for.
/// </summary>
internal sealed class OwnTimePolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// The permission to use the My Work page. It has the name of the Workforce permission, because Time Tracker does not
    /// depend on Workforce, and a permission is granted by its name.
    /// </summary>
    internal static readonly Permission UseWorkforcePortal = new("UseWorkforcePortal");

    /// <summary>
    /// The permission to clock in and out on the Workforce time clock, by the name of the Workforce permission.
    /// </summary>
    internal static readonly Permission PunchTime = new("PunchTime");

    /// <summary>
    /// Initializes a new instance of the <see cref="OwnTimePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public OwnTimePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => TimeTrackerPermissions.TrackOwnTime;

    /// <summary>
    /// Determines whether a user may pick the tools. Which clock keeps somebody's time differs per person, so the permission
    /// of either clock is enough.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick them.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) || await CanPunchAsync(user);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return AIToolAccessDecision.Refuse("This works on the time of a user who signed in.");
        }

        if (!await IsKeptByPunchClockAsync(context.Services, userId, cancellationToken))
        {
            return await AuthorizationService.AuthorizeAsync(context.User, Permission)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse();
        }

        return context.ToolName == GetMyTimeStatusTool.ToolName || await CanPunchAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Nothing was changed: the Workforce time clock keeps the current user's time, and clocking in and out there needs the permissions to use the 'My work' portal and to clock in and out.");
    }

    private async Task<bool> CanPunchAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, UseWorkforcePortal) && await AuthorizationService.AuthorizeAsync(user, PunchTime);
    }

    private static async Task<bool> IsKeptByPunchClockAsync(IServiceProvider services, string userId, CancellationToken cancellationToken)
    {
        var external = await TimeTrackerTools.ExternalClockAsync(services, userId, cancellationToken);

        return external is not null && services.GetServices<IExternalTimeClockPunches>().Any(clock => clock.ClockId == external.Id);
    }
}
