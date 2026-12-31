using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;

namespace CrestApps.OrchardCore.Users.Filters;

/// <summary>
/// Leaves the notifications of the request before for the page after this one. Put it on a page that comes in between,
/// such as the one that asks for a password: a form saved before it says so on the page the person asked for.
/// </summary>
/// <remarks>
/// Orchard Core carries notifications in a cookie, which the first page shown reads and deletes. The page doesn't see the
/// cookie here, so the browser keeps it. A resource filter runs before the action filter that reads it.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class KeepNotificationsAttribute : Attribute, IResourceFilter
{
    // The name Orchard Core gives the cookie unless the site's configuration changes it.
    private const string CookieName = "orch_notify";

    /// <inheritdoc />
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var headers = context.HttpContext.Request.Headers;

        if (StringValues.IsNullOrEmpty(headers.Cookie))
        {
            return;
        }

        headers.Cookie = string.Join("; ", headers.Cookie
            .SelectMany(header => (header ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(cookie => !cookie.StartsWith(CookieName + "=", StringComparison.Ordinal)));
    }

    /// <inheritdoc />
    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
