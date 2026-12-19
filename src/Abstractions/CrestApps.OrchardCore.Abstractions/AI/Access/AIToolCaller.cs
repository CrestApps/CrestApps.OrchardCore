using System.Security.Claims;
using CrestApps.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// Reads who is calling an AI tool. Whether the caller may call it is decided before the tool runs, by the rule the tool
/// declares; a tool reads the caller to act in their name, to find their own records, or to leave out the records they may
/// not see.
/// </summary>
public static class AIToolCaller
{
    /// <summary>
    /// Gets the caller, signed in or not. The caller <see cref="IUserAccessor"/> holds is always trusted, also a visitor who
    /// is not signed in: a phone or SMS channel publishes the customer as a visitor on purpose, even when a staff member's
    /// request starts the turn, so the request's user must not take the customer's place. The request's user counts only
    /// when no accessor is registered.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns>
    /// The caller: a principal that is not authenticated for a visitor, or <see langword="null"/> when nobody makes the call.
    /// </returns>
    public static ClaimsPrincipal Get(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var accessor = services.GetService<IUserAccessor>();

        return accessor is not null
            ? accessor.User
            : services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
    }

    /// <summary>
    /// Gets the caller when they are signed in.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns>The caller, or <see langword="null"/> for a visitor and for a call nobody makes.</returns>
    public static ClaimsPrincipal GetSignedIn(IServiceProvider services)
    {
        return Get(services) is { Identity.IsAuthenticated: true } user
            ? user
            : null;
    }
}
