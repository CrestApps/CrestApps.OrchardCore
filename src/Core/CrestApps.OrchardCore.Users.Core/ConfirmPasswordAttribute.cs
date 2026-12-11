using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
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

        context.Result = new RedirectResult(confirmation.GetConfirmationUrl(PasswordConfirmationRequests.ForAction(httpContext.Request)) ?? "/");
    }
}
