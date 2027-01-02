using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.AI.Agent.Features;

/// <summary>
/// Reads and changes the features of the site as they are now. A scope reads them once and keeps them, and the tool calls of
/// a chat message share one: after a first change a second one was refused, and a feature that was just turned on was still
/// read as off.
/// </summary>
internal static class SiteFeatures
{
    /// <summary>
    /// Runs one step with a features manager of its own scope.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="step">The step, which returns a result that doesn't need the scope any more.</param>
    /// <param name="writes">Whether the step changes the features. What the message changed so far is written first, because a
    /// database such as SQLite takes one writer at a time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<T> RunAsync<T>(IServiceProvider services, Func<IShellFeaturesManager, Task<T>> step, bool writes = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(step);

        if (ShellScope.Current is null)
        {
            return await step(services.GetRequiredService<IShellFeaturesManager>());
        }

        if (writes)
        {
            await AgentToolSession.CommitAsync(services, cancellationToken);
        }

        T result = default;

        await ShellScope.UsingChildScopeAsync(async scope => result = await step(scope.ServiceProvider.GetRequiredService<IShellFeaturesManager>()));

        return result;
    }
}
