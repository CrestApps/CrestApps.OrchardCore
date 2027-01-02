using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// Who may ask for a suggestion: people with <see cref="AISuggestionsPermissions.RequestAISuggestions"/>, about the records
/// its kind lets them. Who may see and decide one: the user it was written for, and people with
/// <see cref="AISuggestionsPermissions.ViewAllAISuggestions"/> (see) or
/// <see cref="AISuggestionsPermissions.ManageAISuggestions"/> (decide).
/// </summary>
public sealed class AISuggestionAccess
{
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionAccess"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public AISuggestionAccess(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Returns whether a user may ask for suggestions. The kind still decides about which records.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may ask.</returns>
    public async Task<bool> CanRequestAsync(ClaimsPrincipal user)
        => user?.Identity?.IsAuthenticated == true
            && await _authorizationService.AuthorizeAsync(user, AISuggestionsPermissions.RequestAISuggestions);

    /// <summary>
    /// Gets whose suggestions a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The scope, or <see langword="null"/> for an anonymous user.</returns>
    public async Task<AISuggestionScope> GetScopeAsync(ClaimsPrincipal user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return await _authorizationService.AuthorizeAsync(user, AISuggestionsPermissions.ViewAllAISuggestions)
            ? new AISuggestionScope(true, AISuggestionUsers.IdOf(user))
            : new AISuggestionScope(false, AISuggestionUsers.IdOf(user));
    }

    /// <summary>
    /// Returns whether a user may see a suggestion.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="suggestion">The suggestion.</param>
    /// <returns><see langword="true"/> when the user may see it.</returns>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, AISuggestion suggestion)
        => suggestion is not null
            && await GetScopeAsync(user) is { } scope
            && (scope.All || string.Equals(scope.UserId, suggestion.UserId, StringComparison.Ordinal));

    /// <summary>
    /// Returns whether a user may accept, reject or undo a suggestion.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="suggestion">The suggestion.</param>
    /// <returns><see langword="true"/> when the user may decide it.</returns>
    public async Task<bool> CanDecideAsync(ClaimsPrincipal user, AISuggestion suggestion)
        => suggestion is not null
            && user?.Identity?.IsAuthenticated == true
            && (string.Equals(AISuggestionUsers.IdOf(user), suggestion.UserId, StringComparison.Ordinal)
                || await _authorizationService.AuthorizeAsync(user, AISuggestionsPermissions.ManageAISuggestions));
}
