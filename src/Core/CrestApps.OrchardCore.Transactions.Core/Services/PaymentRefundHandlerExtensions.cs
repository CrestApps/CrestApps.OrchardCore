using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Transactions.Core.Services;

/// <summary>
/// Raises <see cref="IPaymentRefundHandler.RefundSucceededAsync"/> the same way from every place a refund can
/// finish, so telling the customer never depends on how it finished.
/// </summary>
public static class PaymentRefundHandlerExtensions
{
    // Another writer of the same order or transaction is one more save at the same moment; more than this is a loop.
    private const int MaxAttempts = 5;

    /// <summary>
    /// Tells every handler that <paramref name="refund"/> succeeded, when it has just become succeeded. A refund that
    /// was already succeeded before this change is not reported again. The refund is saved first, with whatever else the
    /// caller's session holds, and each handler then runs and saves in a scope of its own. One that loses to another
    /// writer of the same record runs again on what that writer saved, so refunds made at the same moment are all
    /// recorded. A handler that fails is logged and the rest still run: the refund is already saved and must not be undone
    /// because a message could not be sent.
    /// </summary>
    /// <remarks>
    /// Saving lets go of everything the caller's session read before, so a caller reads an order or transaction again
    /// before it changes one.
    /// </remarks>
    /// <param name="serviceProvider">The provider the handlers are resolved from. They are resolved here rather than
    /// injected, because a handler may itself depend on the services that complete refunds.</param>
    /// <param name="refund">The refund, as given to the refund store.</param>
    /// <param name="previousStatus">The status the refund had before this change.</param>
    /// <param name="logger">The logger for handler failures.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. The money has moved, so it doesn't stop
    /// the refund from being saved.</param>
    public static async Task RefundSucceededAsync(
        this IServiceProvider serviceProvider,
        PaymentRefund refund,
        RefundStatus previousStatus,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(refund);

        if (refund.Status != RefundStatus.Succeeded || previousStatus == RefundStatus.Succeeded)
        {
            return;
        }

        if (serviceProvider.GetService<ISession>() is { } session)
        {
            await session.SaveChangesAsync(CancellationToken.None);
        }

        var handlers = serviceProvider.GetServices<IPaymentRefundHandler>().Select(handler => handler.GetType().Name).ToArray();

        for (var index = 0; index < handlers.Length; index++)
        {
            try
            {
                await RunInOwnScopeAsync(serviceProvider, index, refund, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "A refund handler '{Handler}' failed for refund '{RefundId}'; the refund itself stays recorded.", handlers[index], refund.ItemId);
            }
        }
    }

    private static async Task RunInOwnScopeAsync(IServiceProvider serviceProvider, int index, PaymentRefund refund, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var scope = serviceProvider.CreateAsyncScope();

            try
            {
                await scope.ServiceProvider.GetServices<IPaymentRefundHandler>().ElementAt(index).RefundSucceededAsync(refund, cancellationToken);

                if (scope.ServiceProvider.GetService<ISession>() is { } session)
                {
                    await session.SaveChangesAsync(cancellationToken);
                }

                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                // Someone else saved the order or transaction first: it is read again and the refund added to what they saved.
            }
        }
    }
}
