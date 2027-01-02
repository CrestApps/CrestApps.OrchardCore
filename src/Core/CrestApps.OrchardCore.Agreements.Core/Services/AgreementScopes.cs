using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;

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
    public static Task RunAsync(IServiceProvider services, Func<IServiceProvider, Task> work)
        => UnitOfWork.RunAsync(services, work);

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
