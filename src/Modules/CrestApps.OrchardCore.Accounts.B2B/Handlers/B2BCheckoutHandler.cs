using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Accounts.B2B.Handlers;

/// <summary>
/// Adds the Business account step to an account buyer's checkout, before payment, puts its purchase order number on the order
/// as it completes, and lets go of what the order holds of the account's budget when it ends unpaid.
/// </summary>
public sealed class B2BCheckoutHandler : CheckoutHandlerBase
{
    // After contact and shipping, before payment.
    private const int StepOrder = 3;

    private readonly B2BCheckoutStepService _step;
    private readonly IOrderStore _orders;
    private readonly B2BApprovalService _approvals;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="B2BCheckoutHandler"/> class.
    /// </summary>
    /// <param name="step">The Business account step.</param>
    /// <param name="orders">The order store.</param>
    /// <param name="approvals">The approvals and budgets of business accounts.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public B2BCheckoutHandler(
        B2BCheckoutStepService step,
        IOrderStore orders,
        B2BApprovalService approvals,
        IStringLocalizer<B2BCheckoutHandler> stringLocalizer)
    {
        _step = step;
        _orders = orders;
        _approvals = approvals;
        S = stringLocalizer;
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

        if (context.Session.Steps.Any(step => step.Key == B2BCheckoutStepService.StepKey))
        {
            return;
        }

        context.Session.Steps.Add(new CheckoutFlowStep
        {
            Key = B2BCheckoutStepService.StepKey,
            Title = S["Business account"],
            Description = account.Name,
            Order = StepOrder,
            CollectData = true,
        });

        // An order that already has a purchase order number, such as a quote the buyer asked for with one, doesn't ask
        // for it again: the step starts done, and the buyer can still change it.
        if (context.Session is CheckoutSession session && session.SavedSteps[B2BCheckoutStepService.StepKey] is null &&
            string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) &&
            await _orders.FindByIdAsync(session.ReferenceId) is { PurchaseOrderNumber.Length: > 0 } order)
        {
            session.SavedSteps[B2BCheckoutStepService.StepKey] = new JsonObject { ["PurchaseOrderNumber"] = order.PurchaseOrderNumber };
        }
    }

    public override async Task CompletingAsync(CheckoutFlowCompletingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession session ||
            B2BCheckoutStepService.GetPurchaseOrderNumber(session) is not { } number ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            await _orders.FindByIdAsync(session.ReferenceId) is not { } order ||
            string.Equals(order.PurchaseOrderNumber, number, StringComparison.Ordinal))
        {
            return;
        }

        order.PurchaseOrderNumber = number;
        await _orders.UpdateAsync(order);
    }

    /// <inheritdoc/>
    public override Task FailedAsync(CheckoutFlowFailedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return ReleaseBudgetAsync(context.Flow.Session as CheckoutSession);
    }

    /// <inheritdoc/>
    public override Task CanceledAsync(CheckoutFlowCanceledContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return ReleaseBudgetAsync(context.Flow.Session as CheckoutSession);
    }

    /// <inheritdoc/>
    public override Task ExpiredAsync(CheckoutFlowExpiredContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return ReleaseBudgetAsync(context.Flow.Session as CheckoutSession);
    }

    // An order the store sent to pay, or that was sent for approval, outlives its checkout: it goes back to unpaid and
    // would count against the account's budget for the rest of the month.
    private async Task ReleaseBudgetAsync(CheckoutSession session)
    {
        if (string.IsNullOrEmpty(session?.ReferenceId) ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            await _orders.FindByIdAsync(session.ReferenceId) is not { } order)
        {
            return;
        }

        await _approvals.ReleaseBudgetAsync(order, session.SessionId);
    }
}
