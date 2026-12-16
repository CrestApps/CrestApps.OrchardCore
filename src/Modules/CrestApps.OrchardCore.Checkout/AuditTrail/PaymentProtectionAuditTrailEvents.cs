using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Checkout.AuditTrail;

/// <summary>
/// The Audit Trail events of the card-testing protection.
/// </summary>
internal sealed class PaymentProtectionAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "PaymentProtection";
    public const string CardPaymentsBlocked = "CardPaymentsBlocked";

    public void Configure(AuditTrailOptions options)
    {
        options.For<PaymentProtectionAuditTrailEvents>(CategoryName, S => S["Payment protection"])
            .WithEvent(CardPaymentsBlocked, S => S["Card payments blocked"], S => S["Card payments were declined so often that the store stopped taking card payments from a network, a customer, an IPv6 site or an agent platform for a while, or the store-wide decline-spike action applied."], enableByDefault: true);
    }
}
