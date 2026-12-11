using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Addresses.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.B2B.AI;

/// <summary>
/// Shows a signed-in business buyer the account they buy for, as the Business account page of their storefront account
/// does (<see cref="BusinessAccountPage"/>): its payment terms, what it owes and the credit left, the budget spent this
/// month, their own order limit, its locations, its recent orders (every buyer's for an account admin, their own
/// otherwise) and, for an admin, the orders waiting for their approval. It takes no account and never returns the
/// account's tax id, billing e-mail or punchout keys.
/// </summary>
internal sealed class GetMyBusinessAccountTool : B2BAccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMyBusinessAccount";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a signed-in business buyer: shows the account they buy for, its payment terms, what it owes and the credit left, the monthly budget spent, their order limit, its locations, its recent orders and, for an account admin, the orders waiting for their approval. It takes no account and works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var page = await services.GetRequiredService<BusinessAccountPage>().BuildAsync(caller.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);

        if (page is null)
        {
            return MyBusinessAccountToolResults.NotABuyer;
        }

        var account = page.Account;
        var terms = account.Terms;
        var isAdmin = page.Buyer.Role == AccountMemberRole.Admin;
        var termsService = services.GetRequiredService<AccountTermsService>();
        var orders = new List<object>();

        foreach (var order in page.Orders)
        {
            orders.Add(new
            {
                orderId = order.ItemId,
                number = order.OrderNumber,
                status = order.Status.ToString(),
                total = order.Total ?? order.Subtotal,
                currency = order.Currency,
                placedBy = isAdmin ? order.CustomerEmail : null,
                approval = order.Approval?.Status.ToString(),
                created = await LocalTimeAsync(services, order.CreatedUtc),
            });
        }

        var approvals = new List<object>();

        foreach (var order in page.Approvals)
        {
            approvals.Add(new
            {
                orderId = order.ItemId,
                number = order.OrderNumber,
                amount = order.Approval.Amount,
                currency = order.Approval.Currency,
                reason = order.Approval.Reason,
                requestedBy = order.Approval.RequestedBy,
                requestedAt = await LocalTimeAsync(services, order.Approval.RequestedUtc),
            });
        }

        return Json(new
        {
            account = account.Name,
            yourRole = page.Buyer.Role.ToString(),
            yourOrderLimit = isAdmin ? null : page.Buyer.OrderLimit,
            terms = terms.OffersTerms
                ? new
                {
                    netDays = terms.NetDays,
                    depositPercent = terms.DepositPercent,
                    creditLimit = terms.CreditLimit,
                    availableCredit = terms.CreditLimit is null ? (decimal?)null : await termsService.GetAvailableCreditAsync(account, cancellationToken),
                    requirePurchaseOrder = terms.RequirePurchaseOrder,
                }
                : null,
            owed = page.Owed,
            currency = page.Currency,
            monthlyBudget = account.MonthlyBudget,
            spentThisMonth = page.SpentThisMonth,
            locations = account.Locations.Select(location => new
            {
                name = location.Name,
                address = AddressArguments.Describe(location.Address),
                isBilling = location.IsBilling,
            }).ToList(),
            recentOrders = orders,
            ordersCover = isAdmin ? "every buyer of the account" : "your own orders",
            waitingForYourApproval = isAdmin ? approvals : null,
            note = isAdmin
                ? "Approve or reject a waiting order with decideMyBusinessOrderApproval and its orderId."
                : "An admin of the account approves orders over your limit or the budget.",
        });
    }
}

/// <summary>
/// Approves or rejects, for a signed-in admin of the account they buy for, a buyer's order that went over a limit or the
/// budget, with a note, as the Approve and Reject buttons of the Business account page do
/// (<see cref="BusinessAccountPage.DecideAsync"/>): the buyer is e-mailed the decision, an approved order can then be
/// paid, and a rejected one is canceled. An order of another account answers as one that does not exist.
/// </summary>
internal sealed class DecideMyBusinessOrderApprovalTool : B2BAccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "decideMyBusinessOrderApproval";

    /// <summary>
    /// The longest note kept.
    /// </summary>
    public const int MaxNoteLength = 1000;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderId": {
          "type": "string",
          "description": "The id of the waiting order, from getMyBusinessAccount."
        },
        "decision": {
          "type": "string",
          "enum": ["approve", "reject"],
          "description": "approve lets the buyer pay the order; reject cancels it."
        },
        "note": {
          "type": "string",
          "description": "A note for the buyer, such as why it was rejected. At most 1000 characters."
        }
      },
      "required": ["orderId", "decision"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a signed-in admin of the business account they buy for: approves or rejects a buyer's order that went over a limit or the budget, with a note. The buyer is e-mailed; an approved order can be paid, a rejected one is canceled.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var decision = ReadString(arguments, "decision")?.ToLowerInvariant();

        if (decision is not ("approve" or "reject"))
        {
            return "Nothing was decided: decision must be approve or reject.";
        }

        var note = ReadString(arguments, "note");

        if (note?.Length > MaxNoteLength)
        {
            return $"Nothing was decided: the note is at most {MaxNoteLength} characters.";
        }

        var orderId = ReadString(arguments, "orderId");
        var approve = decision == "approve";
        var (result, order) = await services.GetRequiredService<BusinessAccountPage>().DecideAsync(caller.FindFirstValue(ClaimTypes.NameIdentifier), orderId, approve, note, cancellationToken);

        return result switch
        {
            BusinessOrderDecisionResult.Decided => Json(new
            {
                orderId = order.ItemId,
                number = order.OrderNumber,
                decision = approve ? "approved" : "rejected",
                status = order.Status.ToString(),
                message = approve
                    ? $"You approved order {order.OrderNumber}. The buyer is e-mailed and can pay it now."
                    : $"You rejected order {order.OrderNumber}. The buyer is e-mailed and the order is canceled.",
            }),
            BusinessOrderDecisionResult.NotWaiting => $"Nothing was decided: order {order.OrderNumber} is not waiting for approval.",
            BusinessOrderDecisionResult.NotFound => $"Nothing was decided: your account has no order with the id '{orderId}'. Use getMyBusinessAccount for the orders waiting for your approval.",
            _ => MyBusinessAccountToolResults.NotAnAdmin,
        };
    }
}

/// <summary>
/// What the business buyer self-service tools share.
/// </summary>
internal static class MyBusinessAccountToolResults
{
    /// <summary>
    /// The answer to a caller who buys for no business account.
    /// </summary>
    public const string NotABuyer = "Nothing was found: you don't buy for a business account. An admin of the account adds you as a member.";

    /// <summary>
    /// The answer to a caller who is not an admin of the account they buy for.
    /// </summary>
    public const string NotAnAdmin = "Nothing was decided: only an admin of your business account approves or rejects orders.";
}
