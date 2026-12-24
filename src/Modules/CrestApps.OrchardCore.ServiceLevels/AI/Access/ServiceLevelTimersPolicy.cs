using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ServiceLevels.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Admin;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ServiceLevels.AI.Access;

/// <summary>
/// Checks who may see the service-level timers of the record a call names: somebody who manages service level policies
/// sees every timer, anyone else those of the records their module lets them see, such as the tickets they may view.
/// </summary>
internal sealed class ServiceLevelTimersPolicy : AIToolPermissionPolicy
{
    private readonly IEnumerable<IServiceLevelTimerAccessProvider> _accessProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceLevelTimersPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accessProviders">The providers that tell which records of their kind a user may see the timers of.</param>
    public ServiceLevelTimersPolicy(
        IAuthorizationService authorizationService,
        IEnumerable<IServiceLevelTimerAccessProvider> accessProviders)
        : base(authorizationService)
    {
        _accessProviders = accessProviders;
    }

    /// <inheritdoc/>
    public override Permission Permission => ServiceLevelsPermissions.ManageServiceLevelPolicies;

    /// <summary>
    /// Determines whether a user may pick the tool. No permission says who sees the timers of some records, so whoever may
    /// use the admin may pick it; each call is checked on its record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, AdminPermissions.AccessAdminPanel);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var seesEveryTimer = await ServiceLevelTimerVisibility.SeesEveryTimerAsync(AuthorizationService, context.User);
        var kind = Read(context, "recordKind");
        var id = Read(context, "recordId");

        if (kind is null || id is null)
        {
            // The tool only says which argument is missing.
            return seesEveryTimer
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse("The recordKind and recordId arguments are required.");
        }

        var provider = ServiceLevelTimerVisibility.ByKind(_accessProviders).Values
            .FirstOrDefault(candidate => string.Equals(candidate.SubjectKind, kind, StringComparison.OrdinalIgnoreCase));

        // The answer holds the title of the record and a link to it, so seeing every timer is enough only for a kind of record
        // that has no access rules.
        var isVisible = provider is null
            ? seesEveryTimer
            : (await provider.GetVisibleAsync(context.User, [id], cancellationToken))?.Contains(id) == true;

        return isVisible
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may see the service-level timers of no '{kind}' record with the ID '{id}'. Use the record's own tools to find the right one.");
    }

    private static string Read(AIToolAccessContext context, string argument)
    {
        return context.Arguments.TryGetFirstString(argument, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
    }
}
