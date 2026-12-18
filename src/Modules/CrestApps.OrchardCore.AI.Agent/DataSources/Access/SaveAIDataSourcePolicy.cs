using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.DataConnectors;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.DataSources.Access;

/// <summary>
/// Checks the permission to manage AI data sources. A data connection carries saved credentials, so a call that picks
/// one also needs the permission to manage data connections, as the editor does.
/// </summary>
internal sealed class SaveAIDataSourcePolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SaveAIDataSourcePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public SaveAIDataSourcePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AIPermissions.ManageAIDataSources;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await AuthorizationService.AuthorizeAsync(context.User, Permission) &&
            (!context.Arguments.ContainsKey("dataConnectionId") || await AuthorizationService.AuthorizeAsync(context.User, DataConnectorPermissions.ManageDataConnections))
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse();
    }
}
