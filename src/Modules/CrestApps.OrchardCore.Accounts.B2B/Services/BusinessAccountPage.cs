using CrestApps.OrchardCore.Accounts.B2B.ViewModels;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// What the Business account page of a buyer's storefront account shows and does, there, over the API and through the
/// AI tools: the account the user buys for, its terms and what it owes, its recent orders (every buyer's for an account
/// admin, the user's own otherwise), the orders waiting for an admin's approval and the budget spent this month, and an
/// admin's decision on a waiting order. It always works on the account the user buys for and never takes an account id.
/// </summary>
public sealed class BusinessAccountPage
{
    /// <summary>
    /// How many recent orders the page shows.
    /// </summary>
    public const int RecentOrders = 50;

    private readonly B2BAccountService _accounts;
    private readonly IOrderStore _orders;
    private readonly AccountTermsService _terms;
    private readonly B2BApprovalService _approvals;

    /// <summary>
    /// Initializes a new instance of the <see cref="BusinessAccountPage"/> class.
    /// </summary>
    public BusinessAccountPage(
        B2BAccountService accounts,
        IOrderStore orders,
        AccountTermsService terms,
        B2BApprovalService approvals)
    {
        _accounts = accounts;
        _orders = orders;
        _terms = terms;
        _approvals = approvals;
    }

    /// <summary>
    /// Builds the Business account page of a user.
    /// </summary>
    /// <param name="userId">The signed-in user's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or <see langword="null"/> when the user buys for no account that is on.</returns>
    public async Task<BusinessAccountViewModel> BuildAsync(string userId, CancellationToken cancellationToken = default)
    {
        var account = await _accounts.GetForUserAsync(userId, cancellationToken);
        var buyer = account?.FindBuyer(userId);

        if (account is null || buyer is null)
        {
            return null;
        }

        var (_, orders) = await _orders.PageAsync(new OrderQuery
        {
            AccountId = account.AccountId,
            UserId = buyer.Role == AccountMemberRole.Admin ? null : buyer.UserId,
        }, 0, RecentOrders, cancellationToken);
        var (owed, currency) = await _terms.GetOwedAsync(account, cancellationToken);

        return new BusinessAccountViewModel
        {
            Account = account,
            Buyer = buyer,
            Orders = orders,
            Owed = owed,
            Currency = currency,
            Approvals = buyer.Role == AccountMemberRole.Admin ? await ListApprovalsAsync(account.AccountId, cancellationToken) : [],
            SpentThisMonth = account.MonthlyBudget is null ? null : await _approvals.GetSpentThisMonthAsync(account, currency, cancellationToken: cancellationToken),
        };
    }

    /// <summary>
    /// Returns an account's orders waiting for an admin's approval, oldest first.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The orders.</returns>
    public async Task<IReadOnlyList<Order>> ListApprovalsAsync(string accountId, CancellationToken cancellationToken = default)
    {
        var (_, open) = await _orders.PageAsync(new OrderQuery
        {
            AccountId = accountId,
            Statuses = [OrderStatus.Draft, OrderStatus.AwaitingPayment],
        }, 0, 200, cancellationToken);

        return [.. open.Where(order => order.Approval?.Status == OrderApprovalStatus.Pending).OrderBy(order => order.Approval.RequestedUtc)];
    }

    /// <summary>
    /// Approves or rejects, for an admin of the account the user buys for, one of the account's orders that waits for
    /// approval. The buyer is e-mailed the decision; a rejected order is canceled.
    /// </summary>
    /// <param name="userId">The signed-in user's id.</param>
    /// <param name="orderId">The order's id.</param>
    /// <param name="approve">Whether to approve it.</param>
    /// <param name="note">A note for the buyer, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it went, and the order when it is one of the account's.</returns>
    public async Task<(BusinessOrderDecisionResult Result, Order Order)> DecideAsync(string userId, string orderId, bool approve, string note, CancellationToken cancellationToken = default)
    {
        var account = await _accounts.GetForUserAsync(userId, cancellationToken);
        var buyer = account?.FindBuyer(userId);

        if (account is null || buyer?.Role != AccountMemberRole.Admin)
        {
            return (BusinessOrderDecisionResult.NotAnAdmin, null);
        }

        // An order of another account answers as one that does not exist.
        if (string.IsNullOrEmpty(orderId) || await _orders.FindByIdAsync(orderId, cancellationToken) is not { } order || order.AccountId != account.AccountId)
        {
            return (BusinessOrderDecisionResult.NotFound, null);
        }

        return await _approvals.DecideAsync(order, approve, buyer.UserName ?? buyer.Email, note, cancellationToken)
            ? (BusinessOrderDecisionResult.Decided, order)
            : (BusinessOrderDecisionResult.NotWaiting, order);
    }
}

/// <summary>
/// How an admin's decision on a waiting order went.
/// </summary>
public enum BusinessOrderDecisionResult
{
    /// <summary>
    /// The order was approved or rejected.
    /// </summary>
    Decided,

    /// <summary>
    /// The order is not waiting for approval.
    /// </summary>
    NotWaiting,

    /// <summary>
    /// The account has no such order.
    /// </summary>
    NotFound,

    /// <summary>
    /// The user is not an admin of an account they buy for.
    /// </summary>
    NotAnAdmin,
}
