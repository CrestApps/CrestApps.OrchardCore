using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core;

/// <summary>
/// Does one piece of work in a scope and a session of its own, so what fails takes nothing else with it. A session that was
/// canceled can't be used again, so a loop over independent pieces gives each its own.
/// </summary>
public static class UnitOfWork
{
    /// <summary>
    /// Does the work and saves it. What it throws leaves nothing saved.
    /// </summary>
    /// <param name="scopeFactory">Makes the scope outside a shell scope.</param>
    /// <param name="operation">The work.</param>
    /// <returns>A task that ends when it is saved.</returns>
    public static async Task RunAsync(IServiceScopeFactory scopeFactory, Func<IServiceProvider, Task> operation)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(operation);

        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => RunAsync(scope.ServiceProvider, operation));

            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        await RunAsync(scope.ServiceProvider, operation);
    }

    private static async Task RunAsync(IServiceProvider services, Func<IServiceProvider, Task> operation)
    {
        await operation(services);

        // Saved here rather than when the scope ends, so work whose writes fail counts as failed.
        await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
    }
}
