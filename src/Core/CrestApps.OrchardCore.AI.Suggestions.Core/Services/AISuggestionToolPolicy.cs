using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// The access rule of the AI tool of a suggestion kind: the caller is a signed-in user with
/// <see cref="AISuggestionsPermissions.RequestAISuggestions"/> who may ask for the suggestion about the record the call
/// names, with the check the record's page makes (<see cref="IAISuggestionKind.CanSuggestAsync"/>). The tool is offered to
/// the people who hold that permission and the kind's <see cref="IAISuggestionKind.ToolPermission"/>.
/// </summary>
/// <typeparam name="TKind">The suggestion kind.</typeparam>
public sealed class AISuggestionToolPolicy<TKind> : AllPermissionsPolicy
    where TKind : class, IAISuggestionKind
{
    private readonly TKind _kind;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionToolPolicy{TKind}"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="kind">The suggestion kind.</param>
    public AISuggestionToolPolicy(IAuthorizationService authorizationService, TKind kind)
        : base(authorizationService)
    {
        _kind = kind;
    }

    /// <inheritdoc/>
    public override Permission Permission => _kind.ToolPermission;

    /// <inheritdoc/>
    protected override IEnumerable<Permission> OtherPermissions => [AISuggestionsPermissions.RequestAISuggestions];

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.IsAuthenticated)
        {
            return AIToolAccessDecision.Refuse("Only a signed-in user can ask for suggestions.");
        }

        if (!await AuthorizationService.AuthorizeAsync(context.User, AISuggestionsPermissions.RequestAISuggestions))
        {
            return AIToolAccessDecision.Refuse("The user may not ask for AI suggestions.");
        }

        var request = AISuggestionTool<TKind>.CreateContext(context.Arguments, context.User);

        if (string.IsNullOrEmpty(request.SubjectId))
        {
            return AIToolAccessDecision.Refuse("Say which record: its id.");
        }

        return await _kind.CanSuggestAsync(request, cancellationToken)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The user has no such record, or may not ask for this suggestion about it.");
    }
}
