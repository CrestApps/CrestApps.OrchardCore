using System.Text;
using System.Text.Encodings.Web;
using CrestApps.Core;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// Approvals of account buyers' orders: an order over the buyer's limit, or one that takes the account past its monthly
/// budget, waits for an account admin to approve it before it's paid. An admin's own orders don't.
/// </summary>
/// <remarks>
/// The budget counts what the account's orders this month spent or committed: paid orders, orders waiting for approval
/// or approved and not paid yet, and orders being paid, which <see cref="B2BApprovalPaymentGate"/> marks with a
/// <see cref="Order.BudgetHold"/> under the account's lock (<see cref="GetBudgetLockKey"/>) as their payment begins. A
/// canceled order counts too while a payment of it may still go through, as one a newer order of the same cart replaced can
/// be paid, and for what the store kept of it when it was paid.
/// </remarks>
public sealed class B2BApprovalService
{
    /// <summary>
    /// The kind of the email that asks an account's admins to approve an order.
    /// </summary>
    public const string ApprovalRequestedEmailKind = "b2b-approval-requested";

    /// <summary>
    /// The kind of the email that tells the buyer an admin approved or rejected their order.
    /// </summary>
    public const string ApprovalDecidedEmailKind = "b2b-approval-decided";

    private const string BudgetLockPrefix = "B2B_BUDGET_";

    // A canceled order is listed with both: it can have been paid first, or still be being paid.
    private static readonly OrderStatus[] _paidStatuses = [OrderStatus.Paid, OrderStatus.Canceled];
    private static readonly OrderStatus[] _unpaidStatuses = [OrderStatus.AwaitingPayment, OrderStatus.Draft, OrderStatus.Canceled];

    private readonly IOrderStore _orders;
    private readonly IOrderService _orderService;
    private readonly ISiteService _siteService;
    private readonly ICommerceEmailSender _emailSender;
    private readonly IClock _clock;
    private readonly IShopperCurrency _shopperCurrency;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;
    private readonly ILiveCheckoutLookup _checkouts;
    private readonly KeptOrderMoneyService _keptMoney;
    private readonly IOrderLinkService _orderLinks;

    internal readonly IStringLocalizer S;

    public B2BApprovalService(
        IOrderStore orders,
        IOrderService orderService,
        ISiteService siteService,
        ICommerceEmailSender emailSender,
        IClock clock,
        IStringLocalizer<B2BApprovalService> stringLocalizer,
        IShopperCurrency shopperCurrency,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator,
        ILiveCheckoutLookup checkouts,
        KeptOrderMoneyService keptMoney,
        IOrderLinkService orderLinks)
    {
        _orders = orders;
        _orderService = orderService;
        _siteService = siteService;
        _emailSender = emailSender;
        _clock = clock;
        _shopperCurrency = shopperCurrency;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
        _checkouts = checkouts;
        _keptMoney = keptMoney;
        _orderLinks = orderLinks;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns why a buyer's order of <paramref name="total"/> needs an account admin's approval, or
    /// <see langword="null"/> when it doesn't. An order whose buyer isn't known to the account
    /// (<see cref="B2BAccountService.GetForOrderAsync"/>) has the account's budget only. Limits and budgets are in the
    /// store's currency: an order in one that can't be converted into it needs approval, and so does an order for an account
    /// with a budget once part of what it spent this month can't be.
    /// </summary>
    /// <param name="account">The account the order belongs to.</param>
    /// <param name="buyer">The buyer whose limits the order has, or <see langword="null"/> when the account doesn't know them.</param>
    /// <param name="total">What the order comes to.</param>
    /// <param name="currency">The currency of the total.</param>
    /// <param name="excludeOrderId">The order itself, which isn't counted as spent.</param>
    /// <param name="forBuyer">Whether the reason speaks to the buyer, rather than to others about them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<string> GetReasonAsync(B2BAccount account, AccountBuyer buyer, decimal total, string currency, string excludeOrderId = null, bool forBuyer = true, CancellationToken cancellationToken = default)
    {
        if (account is null || buyer?.Role == AccountMemberRole.Admin || (buyer?.OrderLimit is null && account.MonthlyBudget is null))
        {
            return null;
        }

        var storeCurrency = (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;

        if (await ToStoreCurrencyAsync(total, currency, storeCurrency, cancellationToken) is not { } amount)
        {
            return S["its total is in {0}, which can't be converted to {1}, the currency of the account's limits", currency, storeCurrency];
        }

        if (buyer?.OrderLimit is { } limit && amount > limit)
        {
            return forBuyer
                ? S["it's over your order limit of {0}", ProductPriceFormatter.Format(limit, storeCurrency)]
                : S["it's over {0}'s order limit of {1}", buyer.UserName ?? buyer.Email, ProductPriceFormatter.Format(limit, storeCurrency)];
        }

        if (account.MonthlyBudget is { } budget)
        {
            var spent = await GetSpentThisMonthAsync(account, storeCurrency, excludeOrderId, cancellationToken);

            if (spent.Amount + amount > budget)
            {
                return S["it takes {0} past its monthly budget of {1}, with {2} spent this month", account.Name, ProductPriceFormatter.Format(budget, storeCurrency), ProductPriceFormatter.Format(spent.Amount, storeCurrency)];
            }

            // An order that costs nothing takes nothing from the budget, whatever was spent.
            if (amount > 0m && spent.NotConverted.Count > 0)
            {
                return S["{0} also spent {1} this month, which can't be converted to {2}, the currency of its monthly budget", account.Name, FormatNotConverted(spent), storeCurrency];
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the amounts of a month's spending that couldn't be converted, each in its own currency, such as "€40, £10".
    /// </summary>
    public static string FormatNotConverted(B2BMonthSpending spending)
    {
        ArgumentNullException.ThrowIfNull(spending);

        return string.Join(", ", spending.NotConverted.Select(entry => ProductPriceFormatter.Format(entry.Value, entry.Key)));
    }

    /// <summary>
    /// Returns the key of the lock an account's budget is checked and held under, so its buyers' payments take turns.
    /// </summary>
    public static string GetBudgetLockKey(string accountId)
    {
        ArgumentException.ThrowIfNullOrEmpty(accountId);

        return BudgetLockPrefix + accountId;
    }

    /// <summary>
    /// Returns what the account's orders this calendar month (in UTC) spent or committed, in the store's currency, and
    /// apart from it what can't be converted into that currency: orders paid this month, orders asked to be approved this month and waiting or approved but not paid, and orders whose
    /// payment began this month (their budget hold) in a checkout that hasn't ended. An order counts in the month it was
    /// paid, asked for or held, not the month it was made, so a checkout opened on a month's last day and paid after
    /// midnight counts in the new month. An open checkout that committed nothing doesn't count; the abandoned order sweep
    /// cancels it. A canceled order counts for what was paid this month and not given back, or for its hold while the payment
    /// that made it may still take the money, unless the store, its buyer or its approver ended the order.
    /// </summary>
    public async Task<B2BMonthSpending> GetSpentThisMonthAsync(B2BAccount account, string storeCurrency, string excludeOrderId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        var now = _clock.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        // Every order counts, so each list is read in one query: an order that is paid or canceled between two pages would
        // move another one off both.
        var (_, paid) = await _orders.PageAsync(new OrderQuery
        {
            AccountId = account.AccountId,
            Statuses = _paidStatuses,
            PaidOnOrAfter = monthStart,
        }, 0, int.MaxValue, cancellationToken);

        // An unpaid order may have been made in any month; when it was asked for or held decides, so only those asked for
        // or held this month are read.
        var (_, committedUnpaid) = await _orders.PageAsync(new OrderQuery
        {
            AccountId = account.AccountId,
            Statuses = _unpaidStatuses,
            BudgetCommittedOnOrAfter = monthStart,
        }, 0, int.MaxValue, cancellationToken);

        var unpaid = committedUnpaid.Where(order => order.Status != OrderStatus.Canceled).ToList();
        var canceled = paid.Concat(committedUnpaid).Where(order => order.Status == OrderStatus.Canceled).DistinctBy(order => order.ItemId, StringComparer.Ordinal);

        // A hold stops counting once its checkout ended. Nothing is written to the order then: another page of it may be saving
        // it, and the checkout's coupon and gift card holds are let go in the same commit, which that save would undo.
        var endedCheckouts = await _checkouts.ListEndedSessionIdsAsync(unpaid.Where(order => order.BudgetHold is not null).Select(GetHoldingSessionId), cancellationToken);
        var spent = 0m;
        var notConverted = new SortedDictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (var order in paid.Where(order => order.Status == OrderStatus.Paid).Concat(unpaid).Concat(canceled).Where(order => order.ItemId != excludeOrderId))
        {
            var committed = order.Status == OrderStatus.Canceled
                ? await GetCommittedCanceledAsync(order, monthStart, cancellationToken)
                : GetCommitted(order, monthStart, endedCheckouts);

            if (committed is not { } counted)
            {
                continue;
            }

            if (await ToStoreCurrencyAsync(counted.Amount, counted.Currency, storeCurrency, cancellationToken) is { } converted)
            {
                spent += converted;
            }
            else
            {
                notConverted[counted.Currency] = notConverted.GetValueOrDefault(counted.Currency) + counted.Amount;
            }
        }

        return new B2BMonthSpending { Amount = spent, NotConverted = notConverted };
    }

    // What a canceled order takes from the month's budget. One paid this month, what the store kept of it. One that wasn't, what its payment holds while that payment may still take the money: it then pays the order
    // (OrderPayability). A payment that was declined holds nothing, so a buyer who checks the same cart out again isn't
    // stopped by it; begun again, it is checked again first.
    private async Task<(decimal Amount, string Currency)?> GetCommittedCanceledAsync(Order order, DateTime monthStart, CancellationToken cancellationToken)
    {
        if (order.PaidUtc is { } paidUtc)
        {
            return paidUtc >= monthStart && await _keptMoney.GetAsync(order, cancellationToken) is > 0m and var kept
                ? (kept, order.Currency)
                : null;
        }

        if (order.BudgetHold is not { } held || Since(held.HeldUtc, order) < monthStart || OrderPayability.IsClosed(order))
        {
            return null;
        }

        return await _checkouts.MayStillTakeMoneyAsync(new CheckoutPaymentHold { SessionId = GetHoldingSessionId(order), HeldUtc = held.HeldUtc }, cancellationToken)
            ? (held.Amount, held.Currency ?? order.Currency)
            : null;
    }

    /// <summary>
    /// Holds the order's total against its account's budget as its payment begins, until it's paid or the checkout that is
    /// paying it ends (<see cref="GetSpentThisMonthAsync"/>). The caller holds the account's budget lock and commits before
    /// letting it go.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="checkoutSessionId">The checkout whose payment begins.</param>
    /// <param name="total">The total the payment is for.</param>
    /// <param name="currency">The currency of the total.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task HoldBudgetAsync(Order order, string checkoutSessionId, decimal total, string currency, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentException.ThrowIfNullOrEmpty(checkoutSessionId);

        order.BudgetHold = new OrderBudgetHold
        {
            Amount = total,
            Currency = currency,
            HeldUtc = _clock.UtcNow,
            CheckoutSessionId = checkoutSessionId,
        };

        await _orders.UpdateAsync(order, cancellationToken);
    }

    // What an order takes from the month's budget: a paid order (read by when it was paid) its total; an unpaid one asked
    // for or held this month what an admin is asked to approve (or approved) or what its payment holds; an open checkout,
    // or an unpaid order asked for and held only in an earlier month, nothing.
    private static (decimal Amount, string Currency)? GetCommitted(Order order, DateTime monthStart, IReadOnlyCollection<string> endedCheckouts)
    {
        if (order.Status == OrderStatus.Paid)
        {
            return (order.Total ?? order.Subtotal, order.Currency);
        }

        var heldThisMonth = order.BudgetHold is { } held && Since(held.HeldUtc, order) >= monthStart &&
            !endedCheckouts.Contains(GetHoldingSessionId(order));

        // What an admin is asked to approve, or approved, covers what its payment can hold.
        if (order.Approval is { Status: OrderApprovalStatus.Pending or OrderApprovalStatus.Approved } approval)
        {
            return heldThisMonth || Since(approval.RequestedUtc, order) >= monthStart
                ? (approval.Amount, approval.Currency ?? order.Currency)
                : null;
        }

        return heldThisMonth
            ? (order.BudgetHold.Amount, order.BudgetHold.Currency ?? order.Currency)
            : null;
    }

    // The checkout that made an order's hold. A hold made before holds kept it belongs to the checkout whose payment began last.
    private static string GetHoldingSessionId(Order order)
        => order.BudgetHold.CheckoutSessionId ?? (order.TryGet<CheckoutPaymentHold>(out var paying) ? paying.SessionId : null);

    // A time an order kept, or when it was made for one that didn't keep it.
    private static DateTime Since(DateTime utc, Order order)
        => utc == default ? order.CreatedUtc : utc;

    /// <summary>
    /// Returns whether the payment of an order that began last may still go through, in another checkout than this one.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="checkoutSessionId">This checkout, or <see langword="null"/>.</param>
    /// <param name="holds">Ends a payment that was left unfinished for long, or <see langword="null"/> to only look.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> MayBePaidElsewhereAsync(Order order, string checkoutSessionId = null, ICheckoutPaymentHoldService holds = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return order.TryGet<CheckoutPaymentHold>(out var paying) &&
            !string.Equals(paying.SessionId, checkoutSessionId, StringComparison.Ordinal) &&
            (holds is null
                ? await _checkouts.MayStillTakeMoneyAsync(paying, cancellationToken)
                : await holds.IsHeldByAnotherAsync(paying, checkoutSessionId, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Asks the account's admins to approve the order: it waits, kept as an order to pay, and they're emailed. The caller gives
    /// the order the account first (<see cref="B2BAccountService.AssignAsync"/>).
    /// </summary>
    public async Task RequestAsync(B2BAccount account, Order order, string reason, decimal total, string currency, string buyerName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(order);

        order.Approval = new OrderApproval
        {
            Status = OrderApprovalStatus.Pending,
            Reason = reason,
            Amount = total,
            Currency = currency,
            RequestedUtc = _clock.UtcNow,
            RequestedBy = buyerName,

            // It can name the account's limits and what it spent, which the page of someone who doesn't buy for it leaves out.
            HidesReasonFromBuyer = account.FindBuyer(order.UserId) is null,
        };

        // An order to pay, so it's kept when its checkout ends, and paid from the buyer's orders once approved.
        order.Invoice ??= new OrderInvoice { IsForApproval = true };
        order.ModifiedUtc = _clock.UtcNow;

        await _orderService.AddNoteAsync(order, S["{0} asked {1} to approve the order: {2}.", buyerName, account.Name, reason], OrderNoteKind.Event, buyerName, cancellationToken);
        await _orders.UpdateAsync(order, cancellationToken);
        await EmailAsync(
            ApprovalRequestedEmailKind,
            order,
            account.Buyers.Where(buyer => buyer.Role == AccountMemberRole.Admin).Select(buyer => buyer.Email),
            S["Order {0} needs your approval", order.OrderNumber],
            S["{0} asked you to approve order {1} for {2}: {3}. Approve or reject it on your account page.", buyerName, order.OrderNumber, ProductPriceFormatter.Format(total, currency), reason],
            GetUrl("BusinessAccount"),
            cancellationToken);
    }

    /// <summary>
    /// Records an account admin's decision. A rejected order is canceled, unless the store sent it to someone who buys for no
    /// account and only one of this account's buyers meant to pay it: it then stays for who it was for. Returns whether the
    /// order was waiting.
    /// </summary>
    public async Task<bool> DecideAsync(B2BAccount account, Order order, bool approve, string adminName, string note, CancellationToken cancellationToken = default)
    {
        if (order?.Approval is not { Status: OrderApprovalStatus.Pending } approval || order.Status is not (OrderStatus.Draft or OrderStatus.AwaitingPayment))
        {
            return false;
        }

        approval.Status = approve ? OrderApprovalStatus.Approved : OrderApprovalStatus.Rejected;
        approval.DecidedUtc = _clock.UtcNow;
        approval.DecidedBy = adminName;

        // The page counts a line break as one character, but the browser posts two.
        var kept = note?.ReplaceLineEndings("\n").Trim();
        approval.Note = string.IsNullOrEmpty(kept) ? null : kept[..Math.Min(kept.Length, 1000)];

        await _orderService.AddNoteAsync(order, approve ? S["{0} approved the order.", adminName] : S["{0} rejected the order.", adminName], OrderNoteKind.Event, adminName, cancellationToken);

        var isForPayersAccount = order.IsHeldForPayer();

        if (approve)
        {
            order.ModifiedUtc = _clock.UtcNow;
            await _orders.UpdateAsync(order, cancellationToken);
        }
        else
        {
            await RejectAsync(order, isForPayersAccount, cancellationToken);
        }

        // The order's buyer is told, unless one of this account's buyers only meant to pay it, and so is the buyer who asked for
        // an order that isn't theirs: they pay it from its link, like someone without an account.
        var asker = FindAsker(account, approval.RequestedBy);
        var isAskersOwn = !isForPayersAccount && string.Equals(asker?.UserId, order.UserId, StringComparison.Ordinal);
        var customer = isForPayersAccount ? null : string.IsNullOrWhiteSpace(order.CustomerEmail) ? account?.FindBuyer(order.UserId)?.Email : order.CustomerEmail;

        await EmailDecisionAsync(order, approval, customer, paysFromOrders: !string.IsNullOrEmpty(order.UserId), hidesDetails: approval.HidesReasonFromBuyer || (account is not null && account.FindBuyer(order.UserId) is null), isAsker: false, cancellationToken);

        if (!isAskersOwn && !string.Equals(asker?.Email, customer, StringComparison.OrdinalIgnoreCase))
        {
            await EmailDecisionAsync(order, approval, asker?.Email, paysFromOrders: false, hidesDetails: false, isAsker: true, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Returns what a buyer who asks for an approval is called, for the account's admins.
    /// </summary>
    /// <param name="buyer">The buyer.</param>
    public static string GetAskerName(AccountBuyer buyer)
        => buyer?.UserName ?? buyer?.Email;

    private static AccountBuyer FindAsker(B2BAccount account, string name)
    {
        var named = (account?.Buyers ?? []).Where(buyer => string.Equals(GetAskerName(buyer), name, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();

        // Two buyers can have one name, such as after one left it: nobody is told rather than the wrong one.
        return !string.IsNullOrEmpty(name) && named.Count == 1 ? named[0] : null;
    }

    // A rejected order is canceled. One that the account's buyer only meant to pay stays when it is someone else's, who placed it
    // or whom the store made it for, or when someone else may have paid it already: that payment isn't the account's to refuse.
    // What a buyer of the account began to pay before they asked still counts for it.
    private async Task RejectAsync(Order order, bool isForPayersAccount, CancellationToken cancellationToken)
    {
        var isMadeByStore = order.Invoice is { IsForApproval: false } or { SentUtc: not null } || order.Quote is not null;
        var isBeingPaid = isForPayersAccount && await MayBePaidElsewhereAsync(order, cancellationToken: cancellationToken);
        var isSomeoneElses = isForPayersAccount &&
            (isMadeByStore || !string.IsNullOrEmpty(order.UserId) || (isBeingPaid && order.PayersAccount.IsPaidByAnother));

        if (!isSomeoneElses)
        {
            await _orderService.CancelAsync(order, OrderCancelReason.Rejected, cancellationToken);

            return;
        }

        if (!isBeingPaid)
        {
            B2BAccountService.Release(order, account: null);
        }

        if (!isMadeByStore && order.Status != OrderStatus.Draft)
        {
            // Without the invoice that came with asking, it ends with its checkout again when it isn't paid. One whose checkout
            // ended keeps it, so that it stays open to who placed it.
            order.Invoice = null;
        }

        order.ModifiedUtc = _clock.UtcNow;
        await _orders.UpdateAsync(order, cancellationToken);
    }

    // A buyer the account doesn't have isn't told who decided, or their note, as on the order's page. Who asked for an order that
    // isn't theirs signs in first: someone who isn't signed in pays it for no account.
    private async Task EmailDecisionAsync(Order order, OrderApproval approval, string to, bool paysFromOrders, bool hidesDetails, bool isAsker, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(to))
        {
            return;
        }

        var isApproved = approval.Status == OrderApprovalStatus.Approved;
        var payText = paysFromOrders
            ? S["Pay it from your orders to place it."]
            : isAsker
                ? S["Sign in and open its pay link to pay it."]
                : S["Open its pay link to pay it."];
        var text = (isApproved, hidesDetails) switch
        {
            (true, true) => S["Order {0} was approved. {1}", order.OrderNumber, payText],
            (true, false) => S["{0} approved order {1}. {2}", approval.DecidedBy, order.OrderNumber, payText],
            (false, true) => S["Order {0} was rejected.", order.OrderNumber],
            (false, false) => S["{0} rejected order {1}. {2}", approval.DecidedBy, order.OrderNumber, approval.Note ?? string.Empty],
        };

        await EmailAsync(
            ApprovalDecidedEmailKind,
            order,
            [to],
            isApproved ? S["Order {0} was approved", order.OrderNumber] : S["Order {0} was rejected", order.OrderNumber],
            text,
            paysFromOrders ? GetUrl("AccountOrders") : isApproved ? await _orderLinks.CreatePayUrlAsync(order) : null,
            cancellationToken);
    }

    // The amount in the store's currency, or nothing when it can't be converted: it is never taken for the same number.
    private async Task<decimal?> ToStoreCurrencyAsync(decimal amount, string currency, string storeCurrency, CancellationToken cancellationToken)
    {
        if (amount == 0m || string.IsNullOrEmpty(currency) || string.IsNullOrEmpty(storeCurrency) || string.Equals(currency, storeCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return amount;
        }

        return await _shopperCurrency.ConvertAsync(amount, currency, storeCurrency, isPrice: false, cancellationToken);
    }

    private string GetUrl(string routeName)
        => _httpContextAccessor.HttpContext is { } httpContext ? _linkGenerator.GetUriByRouteValues(httpContext, routeName, values: null) : null;

    private async Task EmailAsync(string kind, Order order, IEnumerable<string> recipients, string subject, string text, string url, CancellationToken cancellationToken)
    {
        var to = string.Join(",", recipients.Where(email => !string.IsNullOrWhiteSpace(email)).Distinct(StringComparer.OrdinalIgnoreCase));

        if (to.Length == 0 || !_emailSender.CanSend)
        {
            return;
        }

        await _emailSender.SendAsync(new CommerceEmail
        {
            Kind = kind,
            To = to,
            Models = OrderEmailModels.For(order),
            Reference = order.OrderNumber,
        }, _ =>
        {
            var body = new StringBuilder(text);
            var encoder = HtmlEncoder.Default;

            if (!string.IsNullOrEmpty(url))
            {
                body.AppendLine().AppendLine().Append(url);
            }

            return Task.FromResult(new CommerceEmailContent
            {
                Subject = subject,
                Text = body.ToString(),
                Html = "<p>" + encoder.Encode(text) + "</p>" + (string.IsNullOrEmpty(url) ? string.Empty : "<p><a href=\"" + encoder.Encode(url) + "\">" + encoder.Encode(url) + "</a></p>"),
                Values = new Dictionary<string, string> { ["Url"] = url ?? string.Empty },
            });
        }, cancellationToken);
    }
}
