using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Conversations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Orchard Core's <see cref="IAIServiceIdentityProvider"/>: work without a person acts as the role its settings name, or
/// as a visitor. The role comes from <see cref="AIServiceIdentityPrincipals.RoleNameProperty"/> when the caller names it,
/// otherwise from the registered <see cref="IAIServiceIdentityRoleSource"/>s. A role that may not be used (it is gone, it
/// is the Administrator role or it holds the site owner permission) is ignored and the work runs as a visitor.
/// </summary>
/// <remarks>
/// Each run as a role is logged at <see cref="LogLevel.Information"/> with the kind of work and the role, which the tool
/// audit records of the run then refer to by the identity's name.
/// </remarks>
public sealed class OrchardCoreAIServiceIdentityProvider : IAIServiceIdentityProvider
{
    private readonly IEnumerable<IAIServiceIdentityRoleSource> _sources;
    private readonly AIServiceIdentityRoles _roles;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreAIServiceIdentityProvider"/> class.
    /// </summary>
    /// <param name="sources">Where the roles of each kind of work are kept.</param>
    /// <param name="roles">Decides which roles may be used.</param>
    /// <param name="logger">The logger.</param>
    public OrchardCoreAIServiceIdentityProvider(
        IEnumerable<IAIServiceIdentityRoleSource> sources,
        AIServiceIdentityRoles roles,
        ILogger<OrchardCoreAIServiceIdentityProvider> logger)
    {
        _sources = sources;
        _roles = roles;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async ValueTask<ClaimsPrincipal> GetPrincipalAsync(AIServiceIdentityContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var roleName = await GetRoleNameAsync(context, cancellationToken);

        if (string.IsNullOrWhiteSpace(roleName))
        {
            return null;
        }

        if (!await _roles.IsUsableAsync(roleName))
        {
            _logger.LogWarning(
                "The AI service identity of {Kind} work (profile '{ProfileId}', workflow '{WorkflowId}') names the role '{RoleName}', which may not be used, so the work runs as a visitor.",
                context.Kind, context.ProfileId, context.WorkflowId, roleName);

            return null;
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "AI service identity: {Kind} work (profile '{ProfileId}', session '{SessionId}', workflow '{WorkflowId}', instance '{WorkflowInstanceId}') runs as the role '{RoleName}'.",
                context.Kind, context.ProfileId, context.SessionId, context.WorkflowId, context.WorkflowInstanceId, roleName);
        }

        return AIServiceIdentityPrincipals.CreateRolePrincipal(context.Kind, roleName);
    }

    private async ValueTask<string> GetRoleNameAsync(AIServiceIdentityContext context, CancellationToken cancellationToken)
    {
        if (context.Properties.TryGetValue(AIServiceIdentityPrincipals.RoleNameProperty, out var value))
        {
            return value as string;
        }

        foreach (var source in _sources)
        {
            var roleName = await source.GetRoleNameAsync(context, cancellationToken);

            if (!string.IsNullOrWhiteSpace(roleName))
            {
                return roleName;
            }
        }

        return null;
    }
}

/// <summary>
/// Reads the role post-session tasks run as from the AI profile's <see cref="AIServiceIdentitySettings"/>.
/// </summary>
public sealed class AIProfilePostSessionRoleSource : IAIServiceIdentityRoleSource
{
    /// <inheritdoc/>
    public async ValueTask<string> GetRoleNameAsync(AIServiceIdentityContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Kind != AIServiceIdentityKind.PostSession || string.IsNullOrEmpty(context.ProfileId))
        {
            return null;
        }

        var profileManager = context.Services.GetRequiredService<IAIProfileManager>();
        var profile = await profileManager.FindByIdAsync(context.ProfileId, cancellationToken);

        // The copy of an earlier version is given its role when it is fetched to be run. A conversation already on it can
        // end later, after the profile's role or tasks changed, so the profile decides again.
        if (profile is not null && profile.TryGet<AIProfileVersionCopy>(out var copy))
        {
            var current = string.IsNullOrEmpty(copy.SourceProfileId)
                ? null
                : await profileManager.FindByIdAsync(copy.SourceProfileId, cancellationToken);

            return current is not null && AIProfileVersionCopyMapper.MayRunAsCurrentRole(current, profile)
                ? current.GetSettings<AIServiceIdentitySettings>()?.RoleName
                : null;
        }

        return profile?.GetSettings<AIServiceIdentitySettings>()?.RoleName;
    }
}
