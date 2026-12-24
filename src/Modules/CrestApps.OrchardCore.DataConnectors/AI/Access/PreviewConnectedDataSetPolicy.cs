using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.DataConnectors.AI.Access;

/// <summary>
/// Checks what the preview of a data set needs, as its admin page does: the permission to manage data sets, and the
/// permission to read that data set.
/// </summary>
internal sealed class PreviewConnectedDataSetPolicy : AIToolPermissionPolicy
{
    private readonly IConnectedDataSetStore _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="PreviewConnectedDataSetPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="dataSets">The connected data sets.</param>
    public PreviewConnectedDataSetPolicy(
        IAuthorizationService authorizationService,
        IConnectedDataSetStore dataSets)
        : base(authorizationService)
    {
        _dataSets = dataSets;
    }

    /// <inheritdoc/>
    public override Permission Permission => DataConnectorPermissions.ManageConnectedDataSets;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // The tool says itself that the ID is missing or names no data set.
        if (DataConnectorAIToolBase.ReadString(context.Arguments, "id") is not { } id ||
            await _dataSets.FindByIdAsync(id, cancellationToken) is not { } dataSet)
        {
            return AIToolAccessDecision.Allow();
        }

        var readPermission = DataConnectorPermissions.CreateReadPermission(dataSet.Name);

        return await AuthorizationService.AuthorizeAsync(context.User, readPermission)
            ? AIToolAccessDecision.Allow(dataSet)
            : AIToolAccessDecision.Refuse($"The current user can manage the data set '{dataSet.DisplayText}' but not read it. A role needs the permission '{readPermission.Name}' to see its rows.");
    }
}
