using CrestApps.OrchardCore.Checkout.Core.Services;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Checkout.AuditTrail;

/// <summary>
/// Writes each first block of the card-testing protection to the Audit Trail, with who was blocked (a masked network,
/// never the address), after how many declines and for how long. <see cref="PaymentProtectionAuditTrailEventHandler"/>
/// keeps the request's address off the event.
/// </summary>
internal sealed class AuditTrailPaymentDeclineBlockHandler : IPaymentDeclineBlockHandler
{
    private readonly IAuditTrailManager _auditTrailManager;

    public AuditTrailPaymentDeclineBlockHandler(IAuditTrailManager auditTrailManager)
    {
        _auditTrailManager = auditTrailManager;
    }

    public Task BlockedAsync(PaymentDeclineBlock block, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(block);

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<CardPaymentsBlockedAuditData>(
            PaymentProtectionAuditTrailEvents.CardPaymentsBlocked,
            PaymentProtectionAuditTrailEvents.CategoryName,
            block.CheckoutSessionId,
            userId: null,
            userName: null,
            Data(block)));
    }

    internal static CardPaymentsBlockedAuditData Data(PaymentDeclineBlock block)
        => new()
        {
            Policy = block.Policy,
            Blocked = block.Blocked,
            Declines = block.Declines,
            Window = block.Window,
            BlockDuration = block.BlockDuration,
            CheckoutSessionId = block.CheckoutSessionId,
            ProviderKey = block.ProviderKey,
        };
}
