using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Tells a buyer who waits for it where their checkout stands.
/// </summary>
public static class CheckoutAnswers
{
    /// <summary>
    /// Completes a checkout for a page or an API route that only answers how that ended. When something the checkout touches
    /// was changed by someone else at the same moment, such as the stock a declined checkout lets go of, the engine throws.
    /// The outcome is stored by then, so the checkout is asked about once more, in a scope of its own.
    /// </summary>
    /// <remarks>
    /// The current scope saves nothing any more after such a conflict, and doesn't say so. A caller that goes on to change
    /// or charge something calls <see cref="ICheckoutEngine.TryCompleteAsync"/> instead and lets the conflict end its work.
    /// </remarks>
    /// <param name="engine">The checkout engine of the current scope.</param>
    /// <param name="services">The current services.</param>
    /// <param name="sessionId">The checkout.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Where the checkout stands.</returns>
    public static async Task<CheckoutCompletionResult> TryCompleteForAnswerAsync(
        this ICheckoutEngine engine,
        IServiceProvider services,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(services);

        try
        {
            return await engine.TryCompleteAsync(sessionId, cancellationToken);
        }
        catch (ConcurrencyException)
        {
            return await CheckoutScopes.RunAsync(
                services,
                own => own.GetRequiredService<ICheckoutEngine>().TryCompleteAsync(sessionId, cancellationToken));
        }
    }
}
