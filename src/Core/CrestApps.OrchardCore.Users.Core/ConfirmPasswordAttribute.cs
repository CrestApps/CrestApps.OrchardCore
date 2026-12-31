using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Asks for the signed-in person's password before the action runs, unless they confirmed it within the last minutes
/// (<see cref="IPasswordConfirmation.Window"/>), then returns to the page. Put it on actions that show something
/// sensitive, such as pay statements. Without the confirmation service the action is refused, never shown unguarded.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class ConfirmPasswordAttribute : Attribute, IAsyncActionFilter
{
    /// <summary>
    /// The name of the query value that says which page of the site a posted form was on.
    /// </summary>
    public const string ReturnUrlKey = "returnUrl";

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var httpContext = context.HttpContext;

        if (httpContext.RequestServices.GetService<IPasswordConfirmation>() is not { } confirmation)
        {
            context.Result = new ForbidResult();

            return;
        }

        if (await confirmation.IsConfirmedAsync(httpContext.User, httpContext.RequestAborted))
        {
            await next();

            return;
        }

        context.Result = new RedirectResult(confirmation.GetConfirmationUrl(ReturnUrl(httpContext.Request, context.ActionDescriptor)) ?? "/");
    }

    // The page itself for a GET; for a form posted after the confirmation ran out, the page the form was on. A site may tell
    // browsers not to say which page that was (Orchard Core's Security feature does), so a button on another page than its
    // action's names it in the address, and a form of an editor comes back to the editor.
    private static string ReturnUrl(HttpRequest request, ActionDescriptor action)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            return request.PathBase + request.Path + request.QueryString;
        }

        if (Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var referer)
            && string.Equals(referer.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase))
        {
            return referer.PathAndQuery;
        }

        var named = request.Query[ReturnUrlKey].ToString();

        // Only a page of this site: "//host" and "/\\host" are addresses of another one.
        if (named.StartsWith('/') && !named.StartsWith("//", StringComparison.Ordinal) && !named.StartsWith("/\\", StringComparison.Ordinal))
        {
            return named;
        }

        return HasPage(request.HttpContext.RequestServices, action) ? request.PathBase + request.Path + request.QueryString : null;
    }

    // Whether the address of a posted form also shows a page.
    private static bool HasPage(IServiceProvider services, ActionDescriptor action)
        => action is ControllerActionDescriptor posted
            && services.GetService<IActionDescriptorCollectionProvider>()?.ActionDescriptors.Items
                .OfType<ControllerActionDescriptor>()
                .Any(candidate => candidate.ControllerTypeInfo == posted.ControllerTypeInfo
                    && string.Equals(candidate.ActionName, posted.ActionName, StringComparison.OrdinalIgnoreCase)
                    && (candidate.ActionConstraints ?? []).OfType<HttpMethodActionConstraint>().All(constraint => constraint.HttpMethods.Contains(HttpMethods.Get))) == true;
}
