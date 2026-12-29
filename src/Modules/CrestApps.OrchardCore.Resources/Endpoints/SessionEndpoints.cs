using System.Security.Claims;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.Resources.Endpoints;

/// <summary>
/// What an open page asks about the person's session (the <c>crestapps-session</c> script): whose session it is, and that
/// the person did something on the page that makes no request, such as typing.
/// </summary>
internal static class SessionEndpoints
{
    public const string StateRouteName = "CrestApps.Session.State";

    public const string StatePattern = "api/crestapps/session";

    public const string ActivityRouteName = "CrestApps.Session.Activity";

    public const string ActivityPattern = "api/crestapps/session/activity";

    public static IEndpointRouteBuilder AddSessionEndpoints(this IEndpointRouteBuilder builder)
    {
        builder.MapGet(StatePattern, HandleState)
            .AllowAnonymous()
            .WithName(StateRouteName);

        builder.MapPost(ActivityPattern, HandleActivity)
            .RequireAuthorization()
            .WithName(ActivityRouteName);

        return builder;
    }

    /// <summary>
    /// Answers whether the caller is signed in and as whom, so a page that was refused knows whether the session ended.
    /// </summary>
    [NotUserActivity]
    internal static IResult HandleState(HttpContext httpContext)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        return Results.Json(new
        {
            signedIn = httpContext.User.Identity?.IsAuthenticated == true,
            user = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier),
        });
    }

    /// <summary>
    /// Does nothing itself: the request is the person's activity, sent only after they typed or clicked on the page, so
    /// the session policy counts it as it counts opening a page.
    /// </summary>
    internal static IResult HandleActivity()
        => Results.NoContent();
}
