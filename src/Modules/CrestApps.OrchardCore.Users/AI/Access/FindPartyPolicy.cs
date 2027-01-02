using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Users.AI.Access;

/// <summary>
/// Checks the permission of the kind of person or organization a call names. Each kind names its own, which the party pickers
/// of the admin check too. A call that names no kind searches the ones the user may search (<see cref="SearchablePartyKinds"/>).
/// </summary>
internal sealed class FindPartyPolicy : AIToolPermissionPolicy
{
    private readonly PartySourceOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="FindPartyPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="options">The kinds of people and organizations, with the permission to search each.</param>
    public FindPartyPolicy(
        IAuthorizationService authorizationService,
        IOptions<PartySourceOptions> options)
        : base(authorizationService)
    {
        _options = options.Value;
    }

    /// <inheritdoc/>
    public override Permission Permission => UserSearchPermissions.SearchUsers;

    /// <summary>
    /// Determines whether a user may pick the tool: they may search at least one kind.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return (await AuthorizationService.GetSearchableKindsAsync(_options, user, FindPartyTool.KnownKinds)).Count > 0;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var available = context.Services.GetService<IPartyDirectory>()?.Kinds ?? [];
        var kinds = FindPartyTool.KnownKinds.Where(kind => available.Contains(kind, StringComparer.Ordinal)).ToList();
        var searchable = await AuthorizationService.GetSearchableKindsAsync(_options, context.User, kinds);

        if (searchable.Count == 0)
        {
            return AIToolAccessDecision.Refuse("The current user may not search people or organizations.");
        }

        // A kind the tool doesn't know, or that no feature provides, leaves nothing to check: the tool searches nothing then.
        var requested = UsersAIToolBase.ReadString(context.Arguments, "kind") is { } name
            ? kinds.Find(kind => string.Equals(kind, name, StringComparison.OrdinalIgnoreCase))
            : null;

        return requested is null || searchable.Contains(requested)
            ? AIToolAccessDecision.Allow(new SearchablePartyKinds(searchable, context.User))
            : AIToolAccessDecision.Refuse($"The current user may not search {requested} records. Leave kind out, or set it to one they may search: {string.Join(", ", searchable)}.");
    }
}
