using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Profiles.Access;

/// <summary>
/// The access rule of an AI tool that changes the tools, tool instances or agents of a profile: the caller needs the
/// permission to manage AI profiles, and may add or remove only what they may pick, as in the profile editor and the AI
/// profiles API (<see cref="AIProfileCapabilityAccess"/>). The tool itself checks nothing about the caller.
/// </summary>
internal abstract class AIProfileCapabilityChangePolicy : AIToolPermissionPolicy
{
    private readonly IAIToolInstanceAccessor _toolInstanceAccessor;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly AIToolDefinitionOptions _toolDefinitions;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileCapabilityChangePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="toolInstanceAccessor">The tool instances.</param>
    /// <param name="toolAccessEvaluator">Decides who may pick a tool.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    protected AIProfileCapabilityChangePolicy(
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        IAIToolInstanceAccessor toolInstanceAccessor,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IOptions<AIToolDefinitionOptions> toolDefinitions)
        : base(authorizationService)
    {
        ProfileManager = profileManager;
        _toolInstanceAccessor = toolInstanceAccessor;
        _toolAccessEvaluator = toolAccessEvaluator;
        _toolDefinitions = toolDefinitions.Value;
    }

    /// <summary>
    /// Gets the AI profile manager.
    /// </summary>
    protected IAIProfileManager ProfileManager { get; }

    /// <inheritdoc/>
    public override Permission Permission => AIPermissions.ManageAIProfiles;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var (before, after) = await GetChangeAsync(context, cancellationToken);

        // The tool itself refuses a call it can't carry out, such as a profile or version that does not exist.
        if (after is null)
        {
            return AIToolAccessDecision.Allow();
        }

        var errors = await AIProfileCapabilityAccess.CheckAsync(
            before,
            after,
            context.User,
            _toolAccessEvaluator,
            _toolInstanceAccessor,
            _toolDefinitions,
            ProfileManager,
            AuthorizationService,
            context.Services,
            cancellationToken);

        await AIProfileCapabilityAccess.CheckOwnedCapabilitiesAsync(context.Services, before, after, context.User, errors, cancellationToken);

        var refusal = AIProfileCapabilityAccess.ToRefusal(errors);

        return refusal is null
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse(refusal);
    }

    /// <summary>
    /// Works out the profile before the call and as the call would save it, without saving anything.
    /// </summary>
    /// <param name="context">The tool call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile before (<see langword="null"/> for a new one) and after; after is <see langword="null"/> when the call changes no capabilities or the tool will refuse it.</returns>
    protected abstract Task<(AIProfile Before, AIProfile After)> GetChangeAsync(AIToolAccessContext context, CancellationToken cancellationToken);
}
