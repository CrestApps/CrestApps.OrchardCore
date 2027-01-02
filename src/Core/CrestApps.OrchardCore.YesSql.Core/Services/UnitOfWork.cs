using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.YesSql.Core.Services;

/// <summary>
/// Runs work in a scope of its own, whose session holds only that work and is saved when it is done. A YesSql session whose
/// save failed, or that was canceled, ignores every later save without an error, and a plain scope's session is never saved
/// on its own, so work that is repeated, or that may fail on its own, runs here.
/// </summary>
public static class UnitOfWork
{
    /// <summary>
    /// Runs work in a scope of its own.
    /// </summary>
    /// <param name="services">The current services.</param>
    /// <param name="work">The work, which resolves its services from the provider it is given.</param>
    /// <returns>A task that ends once the work is saved.</returns>
    public static Task RunAsync(IServiceProvider services, Func<IServiceProvider, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);

        return RunAsync<object>(services, async scoped =>
        {
            await work(scoped);

            return null;
        });
    }

    /// <summary>
    /// Runs work in a scope of its own.
    /// </summary>
    /// <typeparam name="TResult">What the work returns.</typeparam>
    /// <param name="services">The current services.</param>
    /// <param name="work">The work, which resolves its services from the provider it is given.</param>
    /// <returns>What the work returned, once it is saved.</returns>
    public static async Task<TResult> RunAsync<TResult>(IServiceProvider services, Func<IServiceProvider, Task<TResult>> work)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(work);

        TResult result = default;

        // A tenant's scope saves the work when it ends, or discards it when it fails, and then runs what the work left for
        // after its save, such as starting workflows and sending webhooks.
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(async scope => result = await work(scope.ServiceProvider));

            return result;
        }

        // Outside a tenant's scope the same is done here.
        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var session = scope.ServiceProvider.GetService<ISession>();

        try
        {
            result = await work(scope.ServiceProvider);

            if (session is not null)
            {
                await session.SaveChangesAsync();
            }

            return result;
        }
        catch when (session is not null)
        {
            await session.CancelAsync();

            throw;
        }
    }
}
