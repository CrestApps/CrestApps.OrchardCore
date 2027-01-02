using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Chat.Hubs;

/// <summary>
/// Runs the calls of a chat hub on the site as it is now. The connection of a chat stays open while a feature is turned on or
/// off, which starts the site anew.
/// </summary>
public static class ChatHubScope
{
    /// <summary>
    /// Runs a call in a scope of its own, with its own session, which is committed when the call ends.
    /// </summary>
    /// <param name="action">The call, with the services of the scope.</param>
    /// <returns>A task that completes when the call ended.</returns>
    public static Task ExecuteAsync(Func<IServiceProvider, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        return ShellScope.UsingChildScopeAsync(async scope =>
        {
            // The site gets its routes with its first web request, and a message over an open connection isn't one. Without them
            // every link is empty: the admin menu has no pages, and a form has no address to post to.
            if (!scope.ShellContext.HasPipeline())
            {
                await scope.ShellContext.BuildPipelineAsync();
            }

            await action(scope.ServiceProvider);
        });
    }
}
