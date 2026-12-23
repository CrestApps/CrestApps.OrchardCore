using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Runs work in a scope of its own, saved when the work is done: what one piece of work saves, or fails to save, never
/// reaches the next.
/// </summary>
public static class AgreementScopes
{
    /// <summary>
    /// Runs work in a scope of its own.
    /// </summary>
    /// <param name="services">The current services.</param>
    /// <param name="work">The work.</param>
    /// <returns>A task.</returns>
    public static async Task RunAsync(IServiceProvider services, Func<IServiceProvider, Task> work)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(work);

        // A tenant's scope also runs what the work leaves for after its save, such as starting workflows.
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => work(scope.ServiceProvider));

            return;
        }

        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        await work(scope.ServiceProvider);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync();
    }

    /// <summary>
    /// Runs work in a scope of its own in which the site itself changes agreements, whoever is behind the request. Only for
    /// what someone who may has decided before, such as an agreement a client signs as it was sent to them.
    /// </summary>
    /// <param name="services">The current services.</param>
    /// <param name="work">The work.</param>
    /// <returns>A task.</returns>
    public static Task RunForSiteAsync(IServiceProvider services, Func<IServiceProvider, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);

        return RunAsync(services, async scoped =>
        {
            using var asSite = scoped.GetRequiredService<AgreementChanges>().ActAsSite();
            await work(scoped);
        });
    }
}
