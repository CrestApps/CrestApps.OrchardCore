using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Queries;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Queries.Access;

/// <summary>
/// Checks the permission to run the saved query a call names, as the query API does. It can be granted for one query.
/// </summary>
internal sealed class RunQueryPolicy : AIToolRecordPolicy<Query>
{
    private readonly IQueryManager _queryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="RunQueryPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="queryManager">The query manager.</param>
    public RunQueryPolicy(
        IAuthorizationService authorizationService,
        IQueryManager queryManager)
        : base(authorizationService)
    {
        _queryManager = queryManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => QueryPermissions.ExecuteApiAll;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (await AuthorizationService.AuthorizeAsync(user, Permission))
        {
            return true;
        }

        foreach (var query in await _queryManager.ListQueriesAsync())
        {
            if (await AuthorizationService.AuthorizeAsync(user, QueryPermissions.CreatePermissionForQuery(query.Name)))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    protected override async ValueTask<Query> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("name", out var name)
            ? await _queryManager.GetQueryAsync(name.Trim())
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, Query record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, QueryPermissions.CreatePermissionForQuery(record.Name));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("name", out var name)
            ? $"The current user may run no query named '{name}'. Use listQueries to get the names."
            : "The name argument is required.";
    }
}
