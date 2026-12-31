using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Tells a buyer who waits for it where their checkout stands.
/// </summary>
/// <remarks>
/// When something the checkout touches was changed by someone else at the same moment, such as the stock a declined checkout
/// lets go of, <see cref="ICheckoutEngine.TryCompleteAsync"/> throws. The scope saves nothing any more after such a conflict,
/// and doesn't say so. These are for a caller that only answers. One that goes on to change or charge something calls the
/// engine itself and lets the conflict end its work.
/// </remarks>
public static class CheckoutAnswers
{
    /// <summary>
    /// Completes a checkout and says how that ended. A checkout that had ended before the conflict is answered as such, and
    /// what a failed one still holds is let go.
    /// </summary>
    /// <param name="engine">The checkout engine of the current scope.</param>
    /// <param name="services">The current services, used only after a conflict or a failure.</param>
    /// <param name="sessionId">The checkout.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Where the checkout stands.</returns>
    /// <exception cref="ConcurrencyException">The checkout could not be completed because of a conflict, and can be again.</exception>
    public static async Task<CheckoutCompletionResult> TryCompleteForAnswerAsync(
        this ICheckoutEngine engine,
        IServiceProvider services,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(engine);

        CheckoutCompletionResult result;

        try
        {
            result = await engine.TryCompleteAsync(sessionId, cancellationToken);
        }
        catch (ConcurrencyException exception)
        {
            result = await GetEndedAsync(services, sessionId);

            if (result is null)
            {
                throw;
            }

            GetLogger(services).LogWarning(exception, "Checkout '{SessionId}' ended, but something it touches was changed at the same moment.", sessionId);
        }

        // Also when nothing was thrown: an error of a handler, a conflict it noticed included, is only logged.
        if (result?.Status == CheckoutCompletionStatus.Failed)
        {
            await FinishFailureAsync(services, sessionId);
        }

        return result;
    }

    /// <summary>
    /// Does the same for a page or a client that asks again until the checkout has ended. After a conflict that leaves it
    /// open the answer is <see cref="CheckoutCompletionStatus.Pending"/>, and the next request completes it.
    /// </summary>
    /// <param name="engine">The checkout engine of the current scope.</param>
    /// <param name="services">The current services, used only after a conflict or a failure.</param>
    /// <param name="sessionId">The checkout.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Where the checkout stands.</returns>
    public static async Task<CheckoutCompletionResult> TryCompleteForPollAsync(
        this ICheckoutEngine engine,
        IServiceProvider services,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await engine.TryCompleteForAnswerAsync(services, sessionId, cancellationToken);
        }
        catch (ConcurrencyException exception)
        {
            GetLogger(services).LogWarning(exception, "Checkout '{SessionId}' couldn't be completed because something it touches was changed at the same moment. The next request tries again.", sessionId);

            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };
        }
    }

    // Read in a scope of its own, because the current one may still have what it couldn't save.
    private static Task<CheckoutCompletionResult> GetEndedAsync(IServiceProvider services, string sessionId)
        => CheckoutScopes.RunAsync(services, async own =>
            DefaultCheckoutEngine.GetFinishedResult(await own.GetRequiredService<ICheckoutSessionStore>().GetAsync(sessionId, CancellationToken.None)));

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
