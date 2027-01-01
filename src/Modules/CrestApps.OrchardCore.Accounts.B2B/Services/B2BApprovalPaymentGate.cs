using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// Refuses to take payment for an account's order that needs an account admin's approval it doesn't have, whoever pays it
/// and however they got to paying.
/// </summary>
/// <remarks>
/// For an account with a monthly budget, the check runs under the account's lock, and an order that passes holds its
/// total against the budget (<see cref="Order.BudgetHold"/>), committed before the lock is let go. Two of the account's
/// buyers paying at the same moment take turns, and the second one's check counts the first one's order.
/// </remarks>
public sealed class B2BApprovalPaymentGate : ICheckoutPaymentGate
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly B2BCheckoutStepService _step;
    private readonly B2BApprovalService _approvals;
    private readonly B2BAccountService _accounts;
    private readonly IOrderStore _orders;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    public B2BApprovalPaymentGate(
        B2BCheckoutStepService step,
        B2BApprovalService approvals,
        B2BAccountService accounts,
        IOrderStore orders,
        IDistributedLock distributedLock,
        ISession session,
        IStringLocalizer<B2BApprovalPaymentGate> stringLocalizer)
    {
        _step = step;
        _approvals = approvals;
        _accounts = accounts;
        _orders = orders;
        _distributedLock = distributedLock;
        _session = session;
        S = stringLocalizer;
    }

    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession session ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            !session.TryGet<CheckoutInvoice>(out var invoice) ||
            await _orders.FindByIdAsync(session.ReferenceId, cancellationToken) is not { } order)
        {
            return;
        }

        // The buyer would be charged for a checkout that can't complete. It may have got the step since its page was shown.
        if (B2BCheckoutStepService.IsUnfinished(session))
        {
            RefuseUnfinished(context);

            return;
        }

        var account = await _step.GetB2BAccountAsync(session, cancellationToken);

        if (account is null)
        {
            // An account's buyer began to pay it or asked to, and didn't: that payment can't take money any more, as the order's
            // own gate made sure. The order leaves that account once this payment completes, and not when it is declined.
            if (order.IsHeldForPayer() && !order.PayersAccount.IsPaidByAnother)
            {
                order.PayersAccount.IsPaidByAnother = true;
                await CommitAsync(order, cancellationToken);
            }

            return;
        }

        if (await _accounts.IsLeftToAnotherAsync(order, account, cancellationToken))
        {
            context.Refuse(_step.DescribeLeftToAnother());

            return;
        }

        if (B2BCheckoutStepService.LacksPurchaseOrderNumber(account, order, session))
        {
            context.CheckoutChanged = _step.AddStep(session, account, order, startsDone: true);
            RefuseUnfinished(context);

            return;
        }

        if (account.MonthlyBudget is null)
        {
            if (!await RefuseWithoutApprovalAsync(context, session, account, order, invoice, cancellationToken) && await AssignAsync(order, account, session, cancellationToken))
            {
                await CommitAsync(order, cancellationToken);
            }

            return;
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(B2BApprovalService.GetBudgetLockKey(account.AccountId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            context.Refuse(S["Another order for {0} is being paid right now. Please try again in a moment.", account.Name]);

            return;
        }

        await using (locker)
        {
            if (await RefuseWithoutApprovalAsync(context, session, account, order, invoice, cancellationToken))
            {
                return;
            }

            // An order made before its buyer bought for the account counts for it from now on, and one that was placed for no
            // account counts for its payer's.
            await AssignAsync(order, account, session, cancellationToken);
            await _approvals.HoldBudgetAsync(order, session.SessionId, invoice.GrandTotal, invoice.Currency, cancellationToken);

            // Committed while the lock is held, so the account's next payment counts this order.
            await _session.SaveChangesAsync(cancellationToken);
        }
    }

    // Before the provider is asked: an order that someone else saved meanwhile refuses the payment here, and not once it is made.
    private async Task CommitAsync(Order order, CancellationToken cancellationToken)
    {
        await _orders.UpdateAsync(order, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    // An order that is its payer's account's from now on gets the number the payer gave it in the step, or none when they
    // removed the one it had.
    private async Task<bool> AssignAsync(Order order, B2BAccount account, CheckoutSession session, CancellationToken cancellationToken)
    {
        var isChanged = await _accounts.AssignAsync(order, account, cancellationToken);

        if (order.PayersAccount is { IsPaidByAnother: true })
        {
            order.PayersAccount.IsPaidByAnother = false;
            isChanged = true;
        }

        if (!order.IsHeldForPayer() || session.SavedSteps?[B2BCheckoutStepService.StepKey] is null)
        {
            return isChanged;
        }

        var number = B2BCheckoutStepService.GetPurchaseOrderNumber(session);

        if (string.Equals(order.PurchaseOrderNumber, number, StringComparison.Ordinal) ||
            (string.IsNullOrEmpty(number) && account.Terms.RequirePurchaseOrder))
        {
            return isChanged;
        }

        order.PurchaseOrderNumber = number;

        return true;
    }

    private void RefuseUnfinished(CheckoutPaymentBeginningContext context)
        => context.Refuse(S["This order is for your business account. Open the checkout again, fill in the 'Business account' step, then pay."]);

    private async Task<bool> RefuseWithoutApprovalAsync(CheckoutPaymentBeginningContext context, CheckoutSession session, B2BAccount account, Order order, CheckoutInvoice invoice, CancellationToken cancellationToken)
    {
        if (await _step.GetApprovalReasonAsync(session, order, invoice, cancellationToken) is not { } reason)
        {
            return false;
        }

        if (_step.DescribeNoRequest(order, account, session) is { } refusal)
        {
            context.Refuse(refusal);

            return true;
        }

        // A checkout opened before its order was the account's may not have the step to ask in yet, so it gets it. The step is done
        // already, so that it keeps no payment begun before from completing.
        if (_step.AddStep(session, account, order, startsDone: true))
        {
            context.CheckoutChanged = true;
            context.Refuse(S["This order needs approval first: {0}. Open the checkout again and ask for it in the 'Business account' step.", reason]);

            return true;
        }

        context.Refuse(S["This order needs approval first: {0}. Ask for it in the 'Business account' step.", reason]);

        return true;
    }
}
