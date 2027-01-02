using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Accounts.B2B.Handlers;

/// <summary>
/// Adds the Business account step to the checkout of an account's order, before payment, and puts its purchase order number on the order
/// as it completes.
/// </summary>
public sealed class B2BCheckoutHandler : CheckoutHandlerBase
{
    private readonly B2BCheckoutStepService _step;
    private readonly IOrderStore _orders;
    private readonly IPaymentAttemptStore _attempts;

    public B2BCheckoutHandler(B2BCheckoutStepService step, IOrderStore orders, IPaymentAttemptStore attempts)
    {
        _step = step;
        _orders = orders;
        _attempts = attempts;
    }

    public override async Task ActivatingAsync(CheckoutFlowActivatingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _step.GetB2BAccountAsync(context.Session) is not { } account)
        {
            // A step added before the checkout was known not to be an account's, such as a sale at a register, goes.
            foreach (var stale in context.Session.Steps.Where(step => step.Key == B2BCheckoutStepService.StepKey).ToList())
            {
                context.Session.Steps.Remove(stale);
            }

            return;
        }

        _step.AddStep(context.Session, account, await _orders.FindByIdAsync((context.Session as CheckoutSession)?.ReferenceId));
    }

    // A checkout opened for nobody, such as one a shopping agent started, has no step yet when a buyer who signed in takes it
    // over. One whose payment was taken or may still be is left as it is, whatever its status says: a step to fill in would keep
    // that payment from completing. Only the payments on record count: who loads it to save a step or to pay holds its lock.
    public override async Task InitializingAsync(CheckoutFlowInitializingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession { Status: CheckoutSessionStatus.Pending or CheckoutSessionStatus.AwaitingProvider or CheckoutSessionStatus.PaymentPending } session ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            B2BCheckoutStepService.HasStep(session) ||
            !await _step.BuysForAnAccountAsync(session.OwnerId) ||
            (await _attempts.GetBySessionAsync(session.SessionId)).Any(attempt => attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending or PaymentAttemptState.Succeeded) ||
            await _step.GetB2BAccountAsync(session) is not { } account)
        {
            return;
        }

        _step.AddStep(session, account, await _orders.FindByIdAsync(session.ReferenceId));
    }

    public override async Task CompletingAsync(CheckoutFlowCompletingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession session ||
            B2BCheckoutStepService.GetPurchaseOrderNumber(session) is not { } number ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            await _orders.FindByIdAsync(session.ReferenceId) is not { } order ||
            !IsOpenOrPaidBy(order, session) ||
            string.Equals(order.PurchaseOrderNumber, number, StringComparison.Ordinal))
        {
            return;
        }

        // The number its buyer gave the order meanwhile stays when someone else pays it.
        if (!string.IsNullOrEmpty(order.PurchaseOrderNumber) && !B2BCheckoutStepService.IsPaidByABuyer(await _step.GetB2BAccountAsync(session), session))
        {
            return;
        }

        order.PurchaseOrderNumber = number;
        await _orders.UpdateAsync(order);
    }

    // The order is paid already by the time this runs for the checkout that paid it. What another checkout paid, or what was
    // canceled, stays as it is.
    private static bool IsOpenOrPaidBy(Order order, CheckoutSession session)
        => B2BCheckoutStepService.IsOpen(order) ||
            (order.Status == OrderStatus.Paid && string.Equals(order.CheckoutSessionId, session.SessionId, StringComparison.Ordinal));
}
