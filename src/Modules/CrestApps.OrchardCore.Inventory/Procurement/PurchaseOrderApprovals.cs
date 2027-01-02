using System.Security.Claims;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Holds a purchase order for approval when an enabled Approvals policy serves the <c>PurchaseOrder</c> type for its
/// total (plan M16 I): it waits as <see cref="PurchaseOrderStatus.PendingApproval"/>, and the approval request is made
/// once the order is saved, in its own unit of work, so the request's commit never detaches the order.
/// </summary>
internal sealed class PurchaseOrderApprovalHandler : IPurchaseOrderHandler
{
    private readonly IApprovalPolicyResolver _policies;

    public PurchaseOrderApprovalHandler(IApprovalPolicyResolver policies)
    {
        _policies = policies;
    }

    public async Task OrderingAsync(PurchaseOrderOrderingContext context, CancellationToken cancellationToken = default)
    {
        var submission = PurchaseOrderApprovals.Submission(context.Order);

        if (await _policies.ResolveAsync(submission, cancellationToken) is null)
        {
            return;
        }

        context.RequireApproval();

        var requester = context.User ?? new ClaimsPrincipal();

        ShellScope.AddDeferredTask(async scope =>
        {
            var services = scope.ServiceProvider;
            var result = await services.GetRequiredService<IApprovalService>().RequestAsync(submission, requester);

            if (!result.Succeeded)
            {
                services.GetRequiredService<ILogger<PurchaseOrderApprovalHandler>>()
                    .LogWarning("No approval request was made for the purchase order '{PurchaseOrderId}': {Errors}.", submission.SubjectId, string.Join(" ", result.Errors));
            }
        });
    }

    // A canceled or deleted order no longer waits in anyone's approvals. The request is withdrawn once the order is
    // saved, in its own unit of work, as it is made.
    public Task ClosedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
    {
        var purchaseOrderId = order.ItemId;

        ShellScope.AddDeferredTask(async scope =>
        {
            var services = scope.ServiceProvider;

            if (await services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(InventoryConstants.PurchaseOrderApprovalType, purchaseOrderId) is { } pending)
            {
                await services.GetRequiredService<IApprovalService>().CancelAsync(pending, "The purchase order was canceled.");
            }
        });

        return Task.CompletedTask;
    }
}

/// <summary>
/// The <c>PurchaseOrder</c> approval type: approving orders the purchase order; rejecting or withdrawing the request
/// sends it back to a draft.
/// </summary>
internal sealed class PurchaseOrderApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly IPurchaseOrderStore _orders;

    internal readonly IStringLocalizer S;

    public PurchaseOrderApprovalTypeHandler(IPurchaseOrderStore orders, IStringLocalizer<PurchaseOrderApprovalTypeHandler> stringLocalizer)
    {
        _orders = orders;
        S = stringLocalizer;
    }

    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        if (await _orders.FindByIdAsync(context.Request.SubjectId, cancellationToken) is not { Status: PurchaseOrderStatus.PendingApproval } order)
        {
            context.Refuse(S["The purchase order is not waiting for approval."]);

            return;
        }

        context.Request.Title ??= S["Purchase order {0} from {1}", order.Number, order.Supplier ?? string.Empty].Value;
        context.Request.SubjectUrl ??= PurchaseOrderApprovals.SubjectUrl(order.ItemId);
    }

    public override async Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
    {
        if (await _orders.FindByIdAsync(context.Request.SubjectId, cancellationToken) is not { Status: PurchaseOrderStatus.PendingApproval })
        {
            context.Refuse(S["The purchase order is no longer waiting for approval."]);
        }
    }

    public override Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => PurchaseOrderApprovals.DecideLaterAsync(request.SubjectId, approve: true);

    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => PurchaseOrderApprovals.DecideLaterAsync(request.SubjectId, approve: false);

    public override Task CanceledAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => PurchaseOrderApprovals.DecideLaterAsync(request.SubjectId, approve: false);
}

internal static class PurchaseOrderApprovals
{
    public static string SubjectUrl(string purchaseOrderId)
        => $"~/Admin/purchase-orders/{purchaseOrderId}";

    public static ApprovalSubmission Submission(PurchaseOrder order)
        => new()
        {
            SubjectKind = InventoryConstants.PurchaseOrderApprovalType,
            SubjectId = order.ItemId,
            SubjectUrl = SubjectUrl(order.ItemId),
            Title = $"{order.Number} {order.Supplier}".Trim(),
            Amount = order.Total,
            Currency = order.Currency,
        };

    // The decision's hooks run in its unit of work: the purchase order is moved on after it is saved, in its own.
    public static Task DecideLaterAsync(string purchaseOrderId, bool approve)
    {
        ShellScope.AddDeferredTask(async scope =>
        {
            var services = scope.ServiceProvider;
            var orders = services.GetRequiredService<IPurchaseOrderStore>();

            if (await orders.FindByIdAsync(purchaseOrderId) is not { Status: PurchaseOrderStatus.PendingApproval } order)
            {
                return;
            }

            var now = services.GetRequiredService<IClock>().UtcNow;

            order.Status = approve ? PurchaseOrderStatus.Ordered : PurchaseOrderStatus.Draft;
            order.OrderedUtc = approve ? now : null;
            order.ModifiedUtc = now;

            await orders.UpdateAsync(order);
            await services.GetRequiredService<ISession>().SaveChangesAsync();
        });

        return Task.CompletedTask;
    }
}

/// <summary>
/// Registers the <c>PurchaseOrder</c> approval type when Approvals is on.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(ApprovalsConstants.Features.Approvals)]
public sealed class PurchaseOrderApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddApprovalType<PurchaseOrderApprovalTypeHandler>(InventoryConstants.PurchaseOrderApprovalType, type =>
        {
            type.DisplayName = LocalizationSource.Create<PurchaseOrderApprovalTypeHandler>("Purchase order");
            type.Description = LocalizationSource.Create<PurchaseOrderApprovalTypeHandler>("A purchase order marked ordered, before it is sent to the supplier, when a policy serves its total.");
            type.Conditions = ApprovalConditions.Amount;
            // The type moves money, so an e-mailed decision link asks the approver to sign in: a forwarded e-mail is not enough.
            type.RequireSignedInDecision = true;
        });

        services.AddPurchaseOrderHandler<PurchaseOrderApprovalHandler>();
    }
}
