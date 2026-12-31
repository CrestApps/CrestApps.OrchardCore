using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Runs work on one checkout in a scope of its own, saved when the work is done. A YesSql session whose save failed, or
/// that was canceled, ignores every later save without an error, so checkouts handled one after the other never share one.
/// In the background each also starts with the user the run started with.
/// </summary>
public static class CheckoutScopes
{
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

        // Orchard Core gives a background run one HTTP context for everything it does. A request keeps its own user: there the
        // work may sign the buyer in.
        if (services.GetService<IHttpContextAccessor>()?.HttpContext is not { } httpContext ||
            !httpContext.Items.ContainsKey("IsBackground"))
        {
            return await RunInScopeAsync(services, work);
        }

        var user = httpContext.User;

        try
        {
            return await RunInScopeAsync(services, work);
        }
        finally
        {
            httpContext.User = user;
        }
    }

    private static async Task<TResult> RunInScopeAsync<TResult>(IServiceProvider services, Func<IServiceProvider, Task<TResult>> work)
    {
        TResult result = default;

        // A tenant's scope saves the work when it ends, or discards it when it fails, and then runs what the work left for
        // after its save.
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(async scope => result = await work(scope.ServiceProvider));

            return result;
        }

        // Outside a tenant's scope the same is done here.
        await using var scope = services.CreateAsyncScope();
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
