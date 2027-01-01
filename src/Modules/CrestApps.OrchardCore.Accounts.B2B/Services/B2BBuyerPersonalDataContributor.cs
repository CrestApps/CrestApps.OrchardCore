using System.Globalization;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PersonalData;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// Exports and anonymizes what business buying keeps about a person who buys for an account: their spending limit and
/// whether punchout carts sign in as them. Erasing removes their spending limit, turns off a punchout that signs in as them, and
/// takes them off the approvals they asked for that wait for an admin. Their membership itself belongs to the account's members, which the Accounts module manages.
/// </summary>
public sealed class B2BBuyerPersonalDataContributor : IPersonalDataContributor
{
    /// <summary>The record kind of a business buyer.</summary>
    public const string BuyerKind = "B2BBuyer";

    /// <summary>The record kind of an approval they asked for.</summary>
    public const string ApprovalKind = "B2BApproval";

    private const int BatchSize = 200;

    private readonly IB2BAccountStore _accounts;
    private readonly IOrderStore _orders;

    /// <summary>
    /// Initializes a new instance of the <see cref="B2BBuyerPersonalDataContributor"/> class.
    /// </summary>
    /// <param name="accounts">The business account store.</param>
    /// <param name="orders">The order store.</param>
    public B2BBuyerPersonalDataContributor(IB2BAccountStore accounts, IOrderStore orders)
    {
        _accounts = accounts;
        _orders = orders;
    }

    /// <inheritdoc/>
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var userId in context.Subject.UserIds)
        {
            if (await _accounts.FindByBuyerAsync(userId, cancellationToken) is not { } account)
            {
                continue;
            }

            var buyer = account.FindBuyer(userId);
            var record = context.Add(BuyerKind, account.AccountId, account.Name);

            record.Fields["AccountId"] = account.AccountId;
            record.Fields["AccountName"] = account.Name;
            record.Fields[nameof(AccountBuyer.Role)] = buyer?.Role.ToString();
            record.Fields[nameof(AccountBuyer.OrderLimit)] = buyer?.OrderLimit?.ToString(CultureInfo.InvariantCulture);
            record.Fields["PunchoutUser"] = IsPunchoutUser(account, userId).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var userId in context.Subject.UserIds)
        {
            await ForgetWhoAskedAsync(userId, context, cancellationToken);

            if (await _accounts.FindByBuyerAsync(userId, cancellationToken) is not { } account)
            {
                continue;
            }

            var changed = (account.Part.OrderLimits ?? []).RemoveAll(limit => string.Equals(limit?.UserId, userId, StringComparison.Ordinal)) > 0;

            if (IsPunchoutUser(account, userId))
            {
                account.Part.Punchout.Enabled = false;
                account.Part.Punchout.UserId = null;
                account.Part.Punchout.KeyHash = null;
                account.Part.Punchout.KeyCreatedUtc = null;
                changed = true;
            }

            if (!changed)
            {
                continue;
            }

            await _accounts.SaveAsync(account);
            context.Result.Count(BuyerKind);
        }
    }

    // They can have asked for a colleague's order, or someone else's, which isn't erased with their own, and have left the
    // account since.
    private async Task ForgetWhoAskedAsync(string userId, PersonalDataAnonymizeContext context, CancellationToken cancellationToken)
    {
        // Only the orders an approval was asked for, or whose payment began, whenever that was: also those that were paid or
        // canceled before an admin decided.
        var query = new OrderQuery { BudgetCommittedOnOrAfter = DateTime.UnixEpoch };
        var asked = new List<Order>();

        for (var skip = 0; ; skip += BatchSize)
        {
            var (_, orders) = await _orders.PageAsync(query, skip, BatchSize, cancellationToken);

            asked.AddRange(orders.Where(order => order.Approval is not null && string.Equals(order.Approval.RequestedByUserId, userId, StringComparison.Ordinal)));

            if (orders.Count < BatchSize)
            {
                break;
            }
        }

        foreach (var order in asked)
        {
            order.Approval.RequestedBy = null;
            order.Approval.RequestedByUserId = null;
            await _orders.UpdateAsync(order, cancellationToken);
            context.Result.Count(ApprovalKind);
        }
    }

    private static bool IsPunchoutUser(B2BAccount account, string userId)
        => account.Part.Punchout is { } punchout && string.Equals(punchout.UserId, userId, StringComparison.Ordinal);
}
