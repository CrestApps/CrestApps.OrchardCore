using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ServiceLevels.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ServiceLevels.AI.Access;

/// <summary>
/// Checks what the list of service-level risks needs: the permission to manage service-level policies, and, because the
/// list gives the title of each record and a link to it, that the caller may see every record on the page whose module
/// says who sees its records.
/// </summary>
internal sealed class ListServiceLevelRisksPolicy : AIToolPermissionPolicy
{
    private readonly IEnumerable<IServiceLevelTimerAccessProvider> _accessProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListServiceLevelRisksPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accessProviders">The modules that say who sees their records.</param>
    public ListServiceLevelRisksPolicy(
        IAuthorizationService authorizationService,
        IEnumerable<IServiceLevelTimerAccessProvider> accessProviders)
        : base(authorizationService)
    {
        _accessProviders = accessProviders;
    }

    /// <inheritdoc/>
    public override Permission Permission => ServiceLevelsPermissions.ManageServiceLevelPolicies;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var providers = ServiceLevelTimerVisibility.ByKind(_accessProviders);

        // The tool says itself that it doesn't know the status.
        if (!ListServiceLevelRisksTool.TryReadPage(context.Services, context.Arguments, providers, out var filter, out var page, out var pageSize))
        {
            return AIToolAccessDecision.Allow();
        }

        var timers = await context.Services.GetRequiredService<ServiceLevelDueTimers>().ListAsync(filter, (page - 1) * pageSize, pageSize, cancellationToken);

        foreach (var group in timers.GroupBy(timer => timer.Subject.Kind, StringComparer.Ordinal))
        {
            if (!providers.TryGetValue(group.Key, out var provider))
            {
                continue;
            }

            var ids = group.Select(timer => timer.Subject.Id).Distinct(StringComparer.Ordinal).ToList();
            var visible = await provider.GetVisibleAsync(context.User, ids, cancellationToken);

            if (visible is null || !ids.All(visible.Contains))
            {
                return AIToolAccessDecision.Refuse($"This page of the list holds '{group.Key}' records the current user may not see. Name a recordKind whose records they may see, or use the record's own tools.");
            }
        }

        return AIToolAccessDecision.Allow();
    }
}
