using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Writes the access changes a form's editors kept with <see cref="AIToolAccessChangeRecorder.Defer"/>, once the action
/// has run: only those of a form still valid, which is the form that was saved, and none when the action failed.
/// </summary>
public sealed class AIToolAccessChangeFlushFilter : IAsyncActionFilter
{
    /// <inheritdoc/>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var executed = await next();

        if (!context.HttpContext.Items.ContainsKey(AIToolAccessChangeRecorder.PendingKey))
        {
            return;
        }

        context.HttpContext.Items.Remove(AIToolAccessChangeRecorder.PendingKey);

        var recorder = context.HttpContext.RequestServices.GetService<AIToolAccessChangeRecorder>();

        if (recorder is not null)
        {
            var saved = executed.Exception is null || executed.ExceptionHandled;

            await recorder.FlushAsync(saved && executed.ModelState.IsValid, context.HttpContext.RequestAborted);
        }
    }
}
