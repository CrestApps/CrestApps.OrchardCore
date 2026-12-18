using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Orders.AI.Access;

/// <summary>
/// Checks what reading why an order is stuck needs: the permission to manage orders, and the one to manage payments and
/// refunds when the answer holds the payment ledger.
/// </summary>
internal sealed class DiagnoseOrderPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DiagnoseOrderPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public DiagnoseOrderPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => OrderPermissions.ManageOrders;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // The tool reads the ledger when all three stores are there.
        var readsLedger = context.Services.GetService<IPaymentAttemptStore>() is not null &&
            context.Services.GetService<IPaymentRefundStore>() is not null &&
            context.Services.GetService<IPaymentIssueStore>() is not null;

        return !readsLedger || await AuthorizationService.AuthorizeAsync(context.User, TransactionsPermissions.ManageRefunds)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The answer holds the order's payment attempts, refunds and payment issues, which needs the permission to manage payments and refunds. Use getOrder to read the order without them.");
    }
}
