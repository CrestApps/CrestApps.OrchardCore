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
    // One conflict can keep the outcome from being stored, and another what follows it.
    private const int MaxTries = 3;

    /// <summary>
    /// Completes a checkout for a page or an API route that only answers how that ended. When something the checkout touches
    /// was changed by someone else at the same moment, such as the stock a declined checkout lets go of, the engine throws.
    /// The checkout is then asked about again, in a scope of its own, and what a failed one still holds is let go.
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

        var result = await TryCompleteAsync(engine, services, sessionId, cancellationToken);

        if (result?.Status == CheckoutCompletionStatus.Failed)
        {
            await FinishFailureAsync(services, sessionId);
        }

        return result;
    }

    private static async Task<CheckoutCompletionResult> TryCompleteAsync(ICheckoutEngine engine, IServiceProvider services, string sessionId, CancellationToken cancellationToken)
    {
        for (var tries = 1; ; tries++)
        {
            try
            {
                // Once the first try changed something, the rest is done even when the buyer stops waiting.
                return tries == 1
                    ? await engine.TryCompleteAsync(sessionId, cancellationToken)
                    : await CheckoutScopes.RunAsync(services, own => own.GetRequiredService<ICheckoutEngine>().TryCompleteAsync(sessionId, CancellationToken.None));
            }
            catch (ConcurrencyException exception) when (tries < MaxTries)
            {
                GetLogger(services).LogWarning(exception, "Something that checkout '{SessionId}' touches was changed at the same moment, so it is asked about again.", sessionId);
            }
        }
    }

    // Does nothing for a checkout whose failure is finished, which is nearly every one.
    private static async Task FinishFailureAsync(IServiceProvider services, string sessionId)
    {
        try
        {
            await CheckoutScopes.RunAsync(services, async own =>
            {
                if (own.GetRequiredService<ICheckoutEngine>() is DefaultCheckoutEngine engine)
                {
                    await engine.FinishFailureAsync(sessionId);
                }

                return true;
            });
        }
        catch (Exception exception)
        {
            // The answer is known, and the buyer gets it whatever becomes of this.
            GetLogger(services).LogError(exception, "What the failed checkout '{SessionId}' held, such as the balance of a gift card, couldn't be let go.", sessionId);
        }
    }

    private static ILogger GetLogger(IServiceProvider services)
        => services.GetRequiredService<ILogger<DefaultCheckoutEngine>>();
}
