using OrchardCore.AuditTrail.Models;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Checkout.AuditTrail;

/// <summary>
/// Keeps the request's address off the card-testing protection's events, whatever the Audit Trail's address setting says:
/// the request that reached a limit is often the card tester's, or a provider's webhook, and the event names the blocked
/// network already, masked.
/// </summary>
internal sealed class PaymentProtectionAuditTrailEventHandler : AuditTrailEventHandlerBase
{
    public override Task AlterAsync(AuditTrailCreateContext context, AuditTrailEvent auditTrailEvent)
    {
        if (auditTrailEvent is not null &&
            string.Equals(auditTrailEvent.Category, PaymentProtectionAuditTrailEvents.CategoryName, StringComparison.Ordinal))
        {
            auditTrailEvent.ClientIpAddress = null;
        }

        return Task.CompletedTask;
    }
}
