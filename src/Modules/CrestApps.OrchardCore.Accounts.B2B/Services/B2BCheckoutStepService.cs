using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// The Business account step of the checkout of an account's order: the purchase order number the account's invoice carries,
/// required from its buyers when the account says so, and the approval the order needs. A buyer has to save the step before
/// the checkout can complete.
/// </summary>
public sealed class B2BCheckoutStepService
{
    public const string StepKey = "business";

    public const int MaxPurchaseOrderLength = 64;

    private readonly B2BAccountService _accounts;
    private readonly IOrderStore _orders;
    private readonly B2BApprovalService _approvals;

    internal readonly IStringLocalizer S;

    public B2BCheckoutStepService(B2BAccountService accounts, IOrderStore orders, B2BApprovalService approvals, IStringLocalizer<B2BCheckoutStepService> stringLocalizer)
    {
        _accounts = accounts;
        _orders = orders;
        _approvals = approvals;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns why the checkout's order needs an account admin's approval it doesn't have yet, in words for who is paying
    /// it, or <see langword="null"/>. Someone who doesn't buy for the account isn't told its limits or what it spent.
    /// </summary>
    public async Task<string> GetApprovalReasonAsync(CheckoutSession session, Order order, CheckoutInvoice invoice, CancellationToken cancellationToken = default)
    {
        var (account, buyer) = await GetAccountAndBuyerAsync(session, order, cancellationToken);

        return DescribeForPayer(account, session, await FindReasonAsync(account, buyer, order, invoice, cancellationToken));
    }

    /// <summary>
    /// Returns the approval the checkout's order is waiting for or was given, and why it needs one now, if it does.
    /// </summary>
    public async Task<(OrderApproval Approval, string Reason)> GetApprovalAsync(ICheckoutFlowSession flowSession, CancellationToken cancellationToken = default)
    {
        if (flowSession is not CheckoutSession session ||
            !session.TryGet<CheckoutInvoice>(out var invoice) ||
            await _orders.FindByIdAsync(session.ReferenceId, cancellationToken) is not { } order)
        {
            return (null, null);
        }

        return (order.Approval, await GetApprovalReasonAsync(session, order, invoice, cancellationToken));
    }

    /// <summary>
    /// Returns the account a checkout is for, when it's the checkout of an account's order, or <see langword="null"/>. The
    /// order decides, whoever pays it (<see cref="B2BAccountService.GetForOrderAsync"/>).
    /// </summary>
    public async Task<B2BAccount> GetB2BAccountAsync(ICheckoutFlowSession flowSession, CancellationToken cancellationToken = default)
    {
        if (flowSession is not CheckoutSession session ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal))
        {
            return null;
        }

        return (await GetAccountAndBuyerAsync(session, await _orders.FindByIdAsync(session.ReferenceId, cancellationToken), cancellationToken)).Account;
    }

    /// <summary>
    /// Returns whether who is paying a checkout buys for the account, rather than a guest or someone else who opened the
    /// order's pay link.
    /// </summary>
    public static bool IsPaidByABuyer(B2BAccount account, ICheckoutFlowSession flowSession)
        => account?.FindBuyer((flowSession as CheckoutSession)?.OwnerId) is not null;

    /// <summary>
    /// Returns the purchase order number the step was saved with, or <see langword="null"/>.
    /// </summary>
    public static string GetPurchaseOrderNumber(ICheckoutFlowSession session)
        => (session as CheckoutSession)?.SavedSteps?[StepKey]?["PurchaseOrderNumber"]?.GetValue<string>();

    /// <summary>
    /// Saves the step with a purchase order number, and puts it on the checkout's order. Returns the problems, keyed by
    /// field, when it can't be saved.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> SaveAsync(ICheckoutFlowSession flowSession, string purchaseOrderNumber, CancellationToken cancellationToken = default)
        => await SaveAsync(flowSession, purchaseOrderNumber, requestApproval: false, cancellationToken);

    /// <summary>
    /// Saves the step with a purchase order number, and puts it on the checkout's order. An order that needs an account
    /// admin's approval isn't saved: with <paramref name="requestApproval"/>, it's sent for approval. Returns the
    /// problems, keyed by field ("approval" for the approval), when it can't be saved.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> SaveAsync(ICheckoutFlowSession flowSession, string purchaseOrderNumber, bool requestApproval, CancellationToken cancellationToken = default)
    {
        if (flowSession is not CheckoutSession session)
        {
            throw new ArgumentException("A checkout session is required.", nameof(flowSession));
        }

        var problems = new Dictionary<string, string>(StringComparer.Ordinal);

        var order = await _orders.FindByIdAsync(session.ReferenceId, cancellationToken);
        var (account, buyer) = string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal)
            ? await GetAccountAndBuyerAsync(session, order, cancellationToken)
            : (null, null);

        if (account is null)
        {
            problems["purchaseOrderNumber"] = S["This checkout isn't for an account."];

            return problems;
        }

        var isBuyer = IsPaidByABuyer(account, session);
        var number = string.IsNullOrWhiteSpace(purchaseOrderNumber) ? null : purchaseOrderNumber.Trim();

        // Someone else who pays the order from its link doesn't know the account's numbers.
        if (number is null && account.Terms?.RequirePurchaseOrder == true && isBuyer)
        {
            problems["purchaseOrderNumber"] = S["{0} needs a purchase order number for every order.", account.Name];
        }
        else if (number?.Length > MaxPurchaseOrderLength)
        {
            problems["purchaseOrderNumber"] = S["A purchase order number is at most {0} characters.", MaxPurchaseOrderLength];
        }

        if (problems.Count > 0)
        {
            return problems;
        }

        if (order is not null)
        {
            // Someone else who pays the order and leaves the number out keeps the one its buyer gave.
            number ??= isBuyer ? null : order.PurchaseOrderNumber;
            order.PurchaseOrderNumber = number;
            order.AccountId ??= account.AccountId;
            await _orders.UpdateAsync(order, cancellationToken);
        }

        if (order is not null && session.TryGet<CheckoutInvoice>(out var invoice) &&
            await FindReasonAsync(account, buyer, order, invoice, cancellationToken) is { } reason)
        {
            if (order.Approval?.Status == OrderApprovalStatus.Pending)
            {
                problems["approval"] = isBuyer
                    ? S["This order is waiting for approval. We'll email you when it's decided; pay it from your orders then."]
                    : S["This order is waiting for approval. Its buyer is emailed when it's decided; open its pay link again then."];
            }
            else if (requestApproval)
            {
                var payer = account.FindBuyer(session.OwnerId);
                var requestedBy = isBuyer ? payer.UserName ?? payer.Email : S["Someone with the order's pay link"];

                await _approvals.RequestAsync(account, order, reason, invoice.GrandTotal, invoice.Currency, requestedBy, cancellationToken);
                problems["approval"] = isBuyer
                    ? S["Sent for approval. We'll email you when it's decided; pay it from your orders then."]
                    : S["Sent for approval. The order's buyer is emailed when it's decided; open its pay link again then."];
            }
            else
            {
                problems["approval"] = S["This order needs an account admin's approval: {0}.", DescribeForPayer(account, session, reason)];
            }

            return problems;
        }

        session.SavedSteps[StepKey] = new JsonObject { ["PurchaseOrderNumber"] = number };

        return problems;
    }

    private async Task<(B2BAccount Account, AccountBuyer Buyer)> GetAccountAndBuyerAsync(CheckoutSession session, Order order, CancellationToken cancellationToken)
    {
        // A sale at a register is the store's, even when the cashier buys for an account.
        if (session.TryGet<CheckoutCounterSale>(out _) || order is { Channel: OrderChannels.PointOfSale })
        {
            return (null, null);
        }

        return await _accounts.GetForOrderAsync(order, session.OwnerId, cancellationToken);
    }

    private async Task<string> FindReasonAsync(B2BAccount account, AccountBuyer buyer, Order order, CheckoutInvoice invoice, CancellationToken cancellationToken)
        => account is null || order is null || invoice is null || order.Approval?.Covers(invoice.GrandTotal, invoice.Currency) == true
            ? null
            : await _approvals.GetReasonAsync(account, buyer, invoice.GrandTotal, invoice.Currency, order.ItemId, cancellationToken);

    // The reason names the account's limits and what it spent, which are for its buyers and admins.
    private string DescribeForPayer(B2BAccount account, CheckoutSession session, string reason)
        => reason is null || IsPaidByABuyer(account, session) ? reason : S["{0} asks for it on orders like this one", account.Name];
}
