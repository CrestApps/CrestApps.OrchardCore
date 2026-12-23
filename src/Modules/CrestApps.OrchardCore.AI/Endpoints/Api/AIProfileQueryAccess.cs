using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CrestApps.OrchardCore.AI.Endpoints.Api;

/// <summary>
/// Decides whether a caller of the completion API may query a profile.
/// </summary>
internal static class AIProfileQueryAccess
{
    /// <summary>
    /// Checks a profile a request names. A profile that does not exist is reported only to a caller who may query every
    /// profile; anyone else gets the same answer as for a profile they may not use, so an ID can't be guessed.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContext">The request.</param>
    /// <param name="profile">The profile, or <see langword="null"/> when none has the ID the request names.</param>
    /// <returns>The refusal, or <see langword="null"/> when the caller may query the profile.</returns>
    public static async Task<IResult> CheckAsync(IAuthorizationService authorizationService, HttpContext httpContext, AIProfile profile)
    {
        if (!AIApiKeys.AllowsScope(httpContext.User, AIApiKeys.Scopes.Chat) ||
            !await authorizationService.AuthorizeAsync(httpContext.User, AIPermissions.QueryAnyAIProfile, profile))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");
        }

        return profile is null ? TypedResults.NotFound() : null;
    }
}
