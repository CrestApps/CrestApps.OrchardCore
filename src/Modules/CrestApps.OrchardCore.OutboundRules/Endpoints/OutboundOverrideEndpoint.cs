using CrestApps.OrchardCore.OutboundRules.Core.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.OutboundRules.Endpoints;

/// <summary>
/// Lets a person set the refusal of their own call aside from the phone they made it on. It is no part of the API: it
/// takes the person's own sign-in and the token of a page they opened, so no key and no program can call it.
/// </summary>
internal static class OutboundOverrideEndpoint
{
    public static IEndpointRouteBuilder AddOutboundOverrideEndpoint(this IEndpointRouteBuilder builder)
    {
        builder.MapPost("outbound-rules/override", HandleAsync)
            .WithName(OutboundRulesConstants.OverrideRouteName)
            .ExcludeFromDescription()
            .DisableAntiforgery();

        return builder;
    }

    internal static async Task<IResult> HandleAsync(
        [FromForm] string decisionId,
        [FromForm] string reason,
        OutboundOverrides overrides,
        IAntiforgery antiforgery,
        HttpContext httpContext)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(httpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return TypedResults.BadRequest();
        }

        var result = await overrides.CreateAsync(httpContext.User, decisionId, reason, httpContext.RequestAborted);

        if (result.Succeeded)
        {
            return TypedResults.NoContent();
        }

        // Written here rather than with Forbid(), which a page's script would follow to the sign-in page.
        return TypedResults.Problem(
            detail: result.Error,
            statusCode: result.IsForbidden ? StatusCodes.Status403Forbidden : StatusCodes.Status400BadRequest);
    }
}
