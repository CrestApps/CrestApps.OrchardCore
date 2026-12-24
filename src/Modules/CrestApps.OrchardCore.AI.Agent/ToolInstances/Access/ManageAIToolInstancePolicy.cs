using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ToolInstances.Access;

/// <summary>
/// Checks the permission to manage AI tool instances. Changing or deleting an instance somebody else created needs one
/// more permission, as on the admin page. One such instance refuses the whole call, so nothing is deleted halfway.
/// </summary>
internal sealed class ManageAIToolInstancePolicy : AIToolPermissionPolicy
{
    private readonly ISourceCatalogManager<AIToolInstance> _toolInstances;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManageAIToolInstancePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="toolInstances">The tool instances.</param>
    public ManageAIToolInstancePolicy(
        IAuthorizationService authorizationService,
        ISourceCatalogManager<AIToolInstance> toolInstances)
        : base(authorizationService)
    {
        _toolInstances = toolInstances;
    }

    /// <inheritdoc/>
    public override Permission Permission => AIPermissions.ManageAIToolInstances;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var ids = new List<string>();

        if (context.Arguments.TryGetFirstString("instanceId", out var instanceId))
        {
            ids.Add(instanceId.Trim());
        }

        if (AgentToolArguments.TryReadStrings(context.Arguments, "instanceIds", out var instanceIds) && instanceIds is not null)
        {
            ids.AddRange(instanceIds);
        }

        var callerId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        foreach (var id in ids)
        {
            // The tool reports an ID that finds nothing. Whoever manages instances can list them all.
            if (await _toolInstances.FindByIdAsync(id, cancellationToken) is { } instance &&
                !string.IsNullOrEmpty(instance.OwnerId) &&
                !string.Equals(instance.OwnerId, callerId, StringComparison.Ordinal) &&
                !await AuthorizationService.AuthorizeAsync(context.User, AIPermissions.ManageAIToolInstancesCreatedByOthers))
            {
                return AIToolAccessDecision.Refuse($"Nothing was changed: somebody else created the tool instance with the ID '{id}', and the current user may only manage their own.");
            }
        }

        return AIToolAccessDecision.Allow();
    }
}
