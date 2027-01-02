using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Users.Filters;

/// <summary>
/// Leaves the notifications of the request before for the page after this one. Put it on a page that comes in between,
/// such as the one that asks for a password: a form saved before it says so on the page the person asked for.
/// </summary>
/// <remarks>
/// Orchard Core carries notifications in a cookie, which the first page shown reads and deletes. The page doesn't see the
/// cookie here, so the browser keeps it, also when the page shows a notification of its own, which deletes the cookie. A
/// resource filter runs before the action filter that reads it.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class KeepNotificationsAttribute : Attribute, IResourceFilter
{
    /// <inheritdoc />
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var headers = context.HttpContext.Request.Headers;

        if (StringValues.IsNullOrEmpty(headers.Cookie))
        {
            return;
        }

        var configured = context.HttpContext.RequestServices?.GetService<IOptions<DisplayManagementCookieOptions>>()?.Value.Notify;
        var name = string.IsNullOrEmpty(configured) ? DisplayManagementCookieOptions.DefaultNotify : configured;

        headers.Cookie = string.Join("; ", headers.Cookie
            .SelectMany(header => (header ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(cookie => !cookie.StartsWith(name + "=", StringComparison.Ordinal)));

        var response = context.HttpContext.Response;

        response.OnStarting(() =>
        {
            KeepCookie(response.Headers, name);

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Takes back the deletion of the notifications' cookie.
    /// </summary>
    /// <param name="headers">The response's headers.</param>
    /// <param name="name">The cookie's name.</param>
    internal static void KeepCookie(IHeaderDictionary headers, string name)
    {
        if (!StringValues.IsNullOrEmpty(headers.SetCookie))
        {
            headers.SetCookie = headers.SetCookie.Where(cookie => cookie?.StartsWith(name + "=;", StringComparison.Ordinal) != true).ToArray();
        }
    }

    /// <inheritdoc />
    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
