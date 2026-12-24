using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Agent.Profiles.Access;

/// <summary>
/// The access rule of restoreAIProfileVersion: a version can bring back tools, tool instances and agents, and drop the
/// ones added since, so the caller may restore it only when they may pick each of those.
/// </summary>
internal sealed class RestoreAIProfileVersionPolicy : AIProfileCapabilityChangePolicy
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestoreAIProfileVersionPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="toolInstanceAccessor">The tool instances.</param>
    /// <param name="toolAccessEvaluator">Decides who may pick a tool.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <param name="serviceProvider">The services, for the version store when versions are kept.</param>
    public RestoreAIProfileVersionPolicy(
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        IAIToolInstanceAccessor toolInstanceAccessor,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IServiceProvider serviceProvider)
        : base(authorizationService, profileManager, toolInstanceAccessor, toolAccessEvaluator, toolDefinitions)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    protected override async Task<(AIProfile Before, AIProfile After)> GetChangeAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var versionStore = _serviceProvider.GetService<IAIProfileVersionStore>();

        if (versionStore is null ||
            !context.Arguments.TryGetFirstString("profileId", out var profileId) ||
            !context.Arguments.TryGetFirstString("versionId", out var versionId) ||
            string.IsNullOrWhiteSpace(versionId))
        {
            return (null, null);
        }

        var version = await versionStore.FindByIdAsync(versionId.Trim(), cancellationToken);

        if (version?.Snapshot is null || version.ProfileId != profileId?.Trim())
        {
            return (null, null);
        }

        var profile = await ProfileManager.FindByIdAsync(version.ProfileId, cancellationToken);

        if (profile is null)
        {
            return (null, null);
        }

        var restored = profile.Clone();
        AIProfileVersionRestorer.Restore(restored, version.Snapshot);

        return (profile, restored);
    }
}
