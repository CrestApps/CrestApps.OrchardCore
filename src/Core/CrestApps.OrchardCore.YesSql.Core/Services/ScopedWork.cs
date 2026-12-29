using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core.Services;

/// <summary>
/// Runs work in a scope and a database session of its own, saved when the work is done: what one piece of work saves,
/// or fails to save, never reaches the next.
/// </summary>
/// <remarks>
/// Use it in a sweep that does something that can't be undone for each item, such as sending an e-mail or raising an
/// event, and records that it did. In one session for the whole sweep, a single conflict rolls back what was recorded
/// for every item, and the next sweep does all of it again.
/// </remarks>
public static class ScopedWork
{
    private const int MaxAttempts = 5;

    /// <summary>
    /// Runs work in a scope of its own, and saves it.
    /// </summary>
    /// <param name="serviceProvider">The current services.</param>
    /// <param name="work">The work. It resolves its services from the provider it gets.</param>
    /// <returns>A task that completes when the work is saved. An exception saves nothing of it.</returns>
    public static async Task RunAsync(IServiceProvider serviceProvider, Func<IServiceProvider, Task> work)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(work);

        // A tenant's scope also runs what the work leaves for after its save, such as starting workflows.
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => RunAndSaveAsync(scope.ServiceProvider, work));

            return;
        }

        await using var scope = serviceProvider.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        await RunAndSaveAsync(scope.ServiceProvider, work);
    }

    /// <summary>
    /// Runs work in a scope of its own, and runs it again, in a new one, when something else saved the same record in the
    /// meantime. The work has to read the record itself, and do nothing but change it.
    /// </summary>
    /// <param name="serviceProvider">The current services.</param>
    /// <param name="work">The work. It resolves its services from the provider it gets.</param>
    /// <returns>A task that completes when the work is saved.</returns>
    /// <exception cref="ConcurrencyException">The record was changed by something else each time.</exception>
    public static async Task RunUntilSavedAsync(IServiceProvider serviceProvider, Func<IServiceProvider, Task> work)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await RunAsync(serviceProvider, work);

                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                // The next attempt reads what the other one saved.
            }
        }
    }

    // Saved here, not when the scope ends, so whoever runs the work gets the exception of a save that fails.
    private static async Task RunAndSaveAsync(IServiceProvider services, Func<IServiceProvider, Task> work)
    {
        await work(services);

        if (services.GetService<ISession>() is { } session)
        {
            await session.SaveChangesAsync(CancellationToken.None);
        }
    }
}
