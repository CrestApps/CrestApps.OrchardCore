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

    // After contact and shipping, before payment.
    private const int StepOrder = 3;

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
    /// it, or <see langword="null"/>. Only the buyer whose limits the order has is told the limits and what was spent.
    /// </summary>
    public async Task<string> GetApprovalReasonAsync(CheckoutSession session, Order order, CheckoutInvoice invoice, CancellationToken cancellationToken = default)
    {
        var (account, buyer) = await GetAccountAndBuyerAsync(session, order, cancellationToken);

        return DescribeForPayer(account, buyer, session, await FindReasonAsync(account, buyer, session, order, invoice, cancellationToken));
    }

    /// <summary>
    /// Returns the checkout's order, with the approval it is waiting for or was given, and why it needs one now, if it does.
    /// </summary>
    public async Task<(Order Order, string Reason)> GetApprovalAsync(ICheckoutFlowSession flowSession, CancellationToken cancellationToken = default)
    {
        if (flowSession is not CheckoutSession session ||
            !session.TryGet<CheckoutInvoice>(out var invoice) ||
            await _orders.FindByIdAsync(session.ReferenceId, cancellationToken) is not { } order)
        {
            return (null, null);
        }

        return (order, await GetApprovalReasonAsync(session, order, invoice, cancellationToken));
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
    /// Returns whether a checkout has the step.
    /// </summary>
    /// <param name="session">The checkout.</param>
    public static bool HasStep(ICheckoutFlowSession session)
        => session.Steps.Any(step => step.Key == StepKey);

    /// <summary>
    /// Gives a checkout's order, as its payment completes, the account it belongs to: the payer's too, when it was placed for
    /// none. An account that only began to pay an order someone else pays loses it. Returns whether the order changed.
    /// </summary>
    /// <param name="session">The checkout.</param>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> SettleAccountAsync(CheckoutSession session, Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(order);

        var isForPayersAccount = order.BudgetHold is { IsForPayersAccount: true };

        if (!string.IsNullOrEmpty(order.AccountId) && !isForPayersAccount)
        {
            return false;
        }

        var accountId = (await GetAccountAndBuyerAsync(session, order, cancellationToken)).Account?.AccountId;

        if (accountId is null && !isForPayersAccount)
        {
            return false;
        }

        order.AccountId = accountId;
        order.BudgetHold?.IsForPayersAccount = false;

        return true;
    }

    /// <summary>
    /// Returns whether a user buys for an account.
    /// </summary>
    /// <param name="userId">The user id, or <see langword="null"/> for a guest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> BuysForAnAccountAsync(string userId, CancellationToken cancellationToken = default)
        => await _accounts.GetForUserAsync(userId, cancellationToken) is not null;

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

        var reason = session.TryGet<CheckoutInvoice>(out var invoice)
            ? await FindReasonAsync(account, buyer, session, order, invoice, cancellationToken)
            : null;

        // Someone else who pays the order can give the number it lacks, once the step is done, and correct their own. They
        // never change the one its buyer gave.
        var keepsNumber = !isBuyer && IsGivenByBuyer(order, session);

        if (order is not null && (isBuyer || reason is null))
        {
            order.PurchaseOrderNumber = keepsNumber ? order.PurchaseOrderNumber : number;

            // An order that only its payer's account has stays as it is until they paid it.
            if (string.IsNullOrEmpty(order.AccountId) && !await _accounts.IsOnlyForPayerAsync(order, cancellationToken))
            {
                order.AccountId = account.AccountId;
            }

            await _orders.UpdateAsync(order, cancellationToken);
        }

        if (reason is not null)
        {
            if (order.Status == OrderStatus.Canceled)
            {
                problems["approval"] = DescribeReplaced();
            }
            else if (order.Approval?.Status == OrderApprovalStatus.Pending)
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
                problems["approval"] = S["This order needs an account admin's approval: {0}.", DescribeForPayer(account, buyer, session, reason)];
            }

            return problems;
        }

        // The step keeps the number this payer gave, and none when the order has its buyer's.
        session.SavedSteps[StepKey] = new JsonObject { ["PurchaseOrderNumber"] = keepsNumber ? null : number };

        return problems;
    }

    /// <summary>
    /// Adds the step to a checkout of an account's order that doesn't have it yet. Returns whether it was added.
    /// </summary>
    /// <param name="session">The checkout.</param>
    /// <param name="account">The account its order belongs to.</param>
    /// <param name="order">The order, or <see langword="null"/> when it isn't known.</param>
    /// <param name="startsDone">Whether it starts done for a buyer too, as a payment that was begun before could still complete.</param>
    public bool AddStep(ICheckoutFlowSession session, B2BAccount account, Order order, bool startsDone = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(account);

        if (HasStep(session))
        {
            return false;
        }

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = StepKey,
            Title = S["Business account"],
            Description = account.Name,
            Order = StepOrder,
            CollectData = true,
        });

        // An order that already has a purchase order number, such as a quote the buyer asked for with one, doesn't ask
        // for it again, and someone else who pays the order from its link needn't know one: the step starts done, and can
        // still be changed. A payment that needs approval is refused until it was asked for there.
        if (session is CheckoutSession checkout && checkout.SavedSteps[StepKey] is null && order is not null)
        {
            if (!IsPaidByABuyer(account, checkout))
            {
                checkout.SavedSteps[StepKey] = new JsonObject { ["PurchaseOrderNumber"] = null };
            }
            else if (startsDone || !string.IsNullOrEmpty(order.PurchaseOrderNumber))
            {
                checkout.SavedSteps[StepKey] = new JsonObject { ["PurchaseOrderNumber"] = order.PurchaseOrderNumber };
            }
        }

        return true;
    }

    /// <summary>
    /// Returns whether a checkout has the step and it isn't filled in, so a payment of it couldn't complete.
    /// </summary>
    /// <param name="session">The checkout.</param>
    public static bool IsUnfinished(CheckoutSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return HasStep(session) && session.SavedSteps[StepKey] is null;
    }

    /// <summary>
    /// Returns whether a buyer pays an order without the purchase order number their account needs.
    /// </summary>
    /// <param name="account">The account the order belongs to.</param>
    /// <param name="order">The order.</param>
    /// <param name="session">The checkout.</param>
    public static bool LacksPurchaseOrderNumber(B2BAccount account, Order order, ICheckoutFlowSession session)
        => account?.Terms?.RequirePurchaseOrder == true && string.IsNullOrEmpty(order?.PurchaseOrderNumber) && IsPaidByABuyer(account, session);

    /// <summary>
    /// Returns whether an order has a purchase order number that this checkout's payer didn't give it.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="session">The checkout.</param>
    public static bool IsGivenByBuyer(Order order, ICheckoutFlowSession session)
        => !string.IsNullOrEmpty(order?.PurchaseOrderNumber) &&
            !string.Equals(order.PurchaseOrderNumber, GetPurchaseOrderNumber(session), StringComparison.Ordinal);

    /// <summary>
    /// Returns what to tell who pays an order that a newer one replaced and that needs an approval: no admin is asked to
    /// approve it any more.
    /// </summary>
    public string DescribeReplaced()
        => S["This order was replaced when its cart was checked out again, and it would need an approval now. Pay the newer order instead."];

    private async Task<(B2BAccount Account, AccountBuyer Buyer)> GetAccountAndBuyerAsync(CheckoutSession session, Order order, CancellationToken cancellationToken)
    {
        // A sale at a register is the store's, even when the cashier buys for an account.
        if (session.TryGet<CheckoutCounterSale>(out _) || order is { Channel: OrderChannels.PointOfSale })
        {
            return (null, null);
        }

        return await _accounts.GetForOrderAsync(order, session.OwnerId, cancellationToken);
    }

    private async Task<string> FindReasonAsync(B2BAccount account, AccountBuyer buyer, CheckoutSession session, Order order, CheckoutInvoice invoice, CancellationToken cancellationToken)
        => account is null || order is null || invoice is null || IsApproved(order, invoice)
            ? null
            : await _approvals.GetReasonAsync(account, buyer, invoice.GrandTotal, invoice.Currency, order.ItemId, IsPayer(buyer, session), cancellationToken);

    // An approval counts against the budget until its order is paid or canceled. One that was replaced no longer does, so
    // paying it is checked like any other order.
    private static bool IsApproved(Order order, CheckoutInvoice invoice)
        => order.Status != OrderStatus.Canceled && order.Approval?.Covers(invoice.GrandTotal, invoice.Currency) == true;

    private static bool IsPayer(AccountBuyer buyer, CheckoutSession session)
        => buyer is not null && string.Equals(buyer.UserId, session.OwnerId, StringComparison.Ordinal);

    // The reason names the buyer's limit and what the account spent, which are for that buyer and the account's admins.
    private string DescribeForPayer(B2BAccount account, AccountBuyer buyer, CheckoutSession session, string reason)
        => reason is null || IsPayer(buyer, session) ? reason : S["{0} asks for it on orders like this one", account.Name];
}
