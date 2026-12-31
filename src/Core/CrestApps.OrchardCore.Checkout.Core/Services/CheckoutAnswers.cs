using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
    /// The outcome is stored by then, so the checkout is asked about once more, in a scope of its own, and what a failed one
    /// held is let go there too.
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

        CheckoutCompletionResult result = null;

        try
        {
            result = await engine.TryCompleteAsync(sessionId, cancellationToken);
        }
        catch (ConcurrencyException exception)
        {
            GetLogger(services).LogWarning(exception, "Something that checkout '{SessionId}' touches was changed at the same moment, so it is asked about once more.", sessionId);
        }

        // The conflict isn't always thrown: a handler that reads something notices it first, and its error is only logged.
        if (result is null || result.Status == CheckoutCompletionStatus.Failed)
        {
            await FinishFailureAsync(services, sessionId);
        }

        return result ?? await CheckoutScopes.RunAsync(
            services,
            own => own.GetRequiredService<ICheckoutEngine>().TryCompleteAsync(sessionId, cancellationToken));
    }

    // The buyer gets the answer whatever becomes of this, and what the checkout held is let go even when they stop waiting.
    private static async Task FinishFailureAsync(IServiceProvider services, string sessionId)
    {
        try
        {
            await CheckoutScopes.RunAsync(services, async own =>
            {
                if (own.GetRequiredService<ICheckoutEngine>() is DefaultCheckoutEngine engine)
                {
                    await engine.FinishFailureAsync(sessionId, CancellationToken.None);
                }

                return true;
            });
        }
        catch (ConcurrencyException exception)
        {
            GetLogger(services).LogError(exception, "What the failed checkout '{SessionId}' held, such as the balance of a gift card, couldn't be let go.", sessionId);
        }
    }

    private static ILogger GetLogger(IServiceProvider services)
        => services.GetRequiredService<ILogger<DefaultCheckoutEngine>>();
}
