using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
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
    /// Returns whether who is paying a checkout placed its order, and so finds it among their orders.
    /// </summary>
    /// <param name="order">The order, or <see langword="null"/> when it isn't known.</param>
    /// <param name="flowSession">The checkout.</param>
    public static bool IsOwnOrder(Order order, ICheckoutFlowSession flowSession)
        => !string.IsNullOrEmpty(order?.UserId) && string.Equals(order.UserId, (flowSession as CheckoutSession)?.OwnerId, StringComparison.Ordinal);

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
        => await SaveAsync(flowSession, purchaseOrderNumber, requestApproval, holds: null, cancellationToken);

    /// <summary>
    /// Saves the step as <see cref="SaveAsync(ICheckoutFlowSession, string, bool, CancellationToken)"/> does, and ends a payment
    /// of the order that was left unfinished in another checkout, as paying it would, when that is in the way of an approval.
    /// </summary>
    /// <param name="flowSession">The checkout.</param>
    /// <param name="purchaseOrderNumber">The purchase order number, or <see langword="null"/>.</param>
    /// <param name="requestApproval">Whether to ask for the approval the order needs.</param>
    /// <param name="holds">Ends the payment that was left. The caller passes it: it loads checkouts, which use this service.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IReadOnlyDictionary<string, string>> SaveAsync(ICheckoutFlowSession flowSession, string purchaseOrderNumber, bool requestApproval, ICheckoutPaymentHoldService holds, CancellationToken cancellationToken = default)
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
        var keepsNumber = !isBuyer && IsGivenByBuyer(order, account, session);

        // An order that was placed for no account, or that another account began to pay, isn't this one's until its payment
        // begins: the step keeps the number until then. One that was paid or canceled meanwhile stays as it is.
        if (IsOpen(order) && (isBuyer || reason is null) &&
            (B2BAccountService.IsOf(order, account) || (string.IsNullOrEmpty(order.AccountId) && !await _accounts.IsOnlyForPayerAsync(order, cancellationToken))))
        {
            order.PurchaseOrderNumber = keepsNumber ? order.PurchaseOrderNumber : number;
            order.AccountId = account.AccountId;

            await _orders.UpdateAsync(order, cancellationToken);
        }

        if (reason is not null)
        {
            if (DescribeNoRequest(order, account, session) is { } refusal)
            {
                problems["approval"] = refusal;
            }
            else if (B2BAccountService.GetApproval(order, account)?.Status == OrderApprovalStatus.Pending)
            {
                problems["approval"] = IsOwnOrder(order, session)
                    ? S["This order is waiting for approval. We'll email you when it's decided; pay it from your orders then."]
                    : isBuyer
                        ? S["This order is waiting for approval. Once it's approved, open its pay link again."]
                        : S["This order is waiting for approval. Its buyer is emailed when it's decided; open its pay link again then."];
            }
            else if (requestApproval && await _accounts.IsLeftToAnotherAsync(order, account, cancellationToken))
            {
                problems["approval"] = DescribeLeftToAnother();
            }
            else if (requestApproval && !B2BAccountService.IsOf(order, account) && await _approvals.MayBePaidElsewhereAsync(order, session.SessionId, holds, cancellationToken))
            {
                problems["approval"] = S["A payment for this order was already started on another page and may still go through. Finish it there, or ask again in a few minutes."];
            }
            else if (requestApproval)
            {
                // Ending a payment that was left commits, and the order it loaded is an old copy then.
                order = await _orders.FindByIdAsync(session.ReferenceId, cancellationToken);

                if (!IsOpen(order))
                {
                    problems["approval"] = S["This order was paid or canceled meanwhile, so it needs no approval."];

                    return problems;
                }

                if (DescribeNoRequest(order, account, session) is { } decidedMeanwhile)
                {
                    problems["approval"] = decidedMeanwhile;

                    return problems;
                }

                var payer = account.FindBuyer(session.OwnerId);
                var requestedBy = isBuyer ? payer.UserName ?? payer.Email : S["Someone with the order's pay link"];

                await _accounts.AssignAsync(order, account, cancellationToken);
                order.PurchaseOrderNumber = isBuyer ? number : order.PurchaseOrderNumber;
                await _approvals.RequestAsync(account, order, reason, invoice.GrandTotal, invoice.Currency, requestedBy, session.SessionId, cancellationToken);
                problems["approval"] = IsOwnOrder(order, session)
                    ? S["Sent for approval. We'll email you when it's decided; pay it from your orders then."]
                    : isBuyer
                        ? S["Sent for approval. We'll email you when it's decided; open its pay link again then."]
                        : number is null || keepsNumber
                            ? S["Sent for approval. The order's buyer is emailed when it's decided; open its pay link again then."]
                            : S["Sent for approval. The order's buyer is emailed when it's decided; open its pay link again then, and give the purchase order number again."];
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
            else if (B2BAccountService.GetPurchaseOrderNumber(order, account) is var number && (startsDone || !string.IsNullOrEmpty(number)))
            {
                checkout.SavedSteps[StepKey] = new JsonObject { ["PurchaseOrderNumber"] = number };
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
        => account?.Terms?.RequirePurchaseOrder == true &&
            string.IsNullOrEmpty(B2BAccountService.GetPurchaseOrderNumber(order, account)) &&
            string.IsNullOrEmpty(GetPurchaseOrderNumber(session)) &&
            IsPaidByABuyer(account, session);

    /// <summary>
    /// Returns whether an order has a purchase order number that this checkout's payer didn't give it.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="account">The account the order belongs to.</param>
    /// <param name="session">The checkout.</param>
    public static bool IsGivenByBuyer(Order order, B2BAccount account, ICheckoutFlowSession session)
        => B2BAccountService.GetPurchaseOrderNumber(order, account) is { Length: > 0 } number &&
            !string.Equals(number, GetPurchaseOrderNumber(session), StringComparison.Ordinal);

    /// <summary>
    /// Returns whether an order can still change before it is paid: it was neither paid nor canceled.
    /// </summary>
    /// <param name="order">The order, or <see langword="null"/> when it isn't known.</param>
    public static bool IsOpen(Order order)
        => order is { Status: OrderStatus.Draft or OrderStatus.AwaitingPayment };

    /// <summary>
    /// Returns what to tell who pays an order that needs an approval they can't ask for, or <see langword="null"/> when they can:
    /// no admin is asked to approve a canceled order, and once the account approved an order, only its buyers ask for another
    /// total.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="account">The account the order belongs to.</param>
    /// <param name="session">The checkout.</param>
    public string DescribeNoRequest(Order order, B2BAccount account, ICheckoutFlowSession session)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(account);

        if (order.Status == OrderStatus.Canceled)
        {
            return DescribeCanceled(order);
        }

        return !IsPaidByABuyer(account, session) && B2BAccountService.GetApproval(order, account)?.Status == OrderApprovalStatus.Approved
            ? S["An account admin approved this order for another total. Go back to what was approved, or sign in as a buyer of {0} to ask for the new total.", account.Name]
            : null;
    }

    private string DescribeCanceled(Order order)
        => order.CancelReason switch
        {
            OrderCancelReason.Replaced => S["This order was replaced when its cart was checked out again, and it would need an approval now. Pay the newer order instead."],
            OrderCancelReason.Rejected => S["An account admin rejected this order, so it can't be paid."],
            _ => S["This order was canceled, so it can't be paid."],
        };

    /// <summary>
    /// Returns what to tell a buyer who pays an order that another account was asked to approve
    /// (<see cref="B2BAccountService.IsLeftToAnotherAsync"/>).
    /// </summary>
    public string DescribeLeftToAnother()
        => S["Another business was asked to approve paying this order already. Ask the store for an order of your own."];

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
        => account is null || order is null || invoice is null || IsApproved(account, order, invoice)
            ? null
            : await _approvals.GetReasonAsync(account, buyer, invoice.GrandTotal, invoice.Currency, order.ItemId, IsPayer(buyer, session), cancellationToken);

    // An approval counts against the budget until its order is paid or canceled. One that was replaced no longer does, so
    // paying it is checked like any other order. It is the word of the account the order had then, and of no other.
    private static bool IsApproved(B2BAccount account, Order order, CheckoutInvoice invoice)
        => order.Status != OrderStatus.Canceled && B2BAccountService.GetApproval(order, account)?.Covers(invoice.GrandTotal, invoice.Currency) == true;

    private static bool IsPayer(AccountBuyer buyer, CheckoutSession session)
        => buyer is not null && string.Equals(buyer.UserId, session.OwnerId, StringComparison.Ordinal);

    // The reason names the buyer's limit and what the account spent, which are for that buyer and the account's admins.
    private string DescribeForPayer(B2BAccount account, AccountBuyer buyer, CheckoutSession session, string reason)
        => reason is null || IsPayer(buyer, session) ? reason : S["{0} asks for it on orders like this one", account.Name];
}
