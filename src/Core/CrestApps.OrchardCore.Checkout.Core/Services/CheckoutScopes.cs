using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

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
            return await UnitOfWork.RunAsync(services, work);
        }

        var user = httpContext.User;

        try
        {
            return await UnitOfWork.RunAsync(services, work);
        }
        finally
        {
            httpContext.User = user;
        }
    }
}
