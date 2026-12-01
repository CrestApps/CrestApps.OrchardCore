using CrestApps.OrchardCore.Checkout.AuditTrail;
using CrestApps.OrchardCore.Checkout.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Writes the card-testing protection's first block of a network, a customer, an IPv6 site, an agent platform or the
/// store to the Audit Trail, with the network masked.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, PaymentProtectionAuditTrailEvents>();
        services.AddScoped<IPaymentDeclineBlockHandler, AuditTrailPaymentDeclineBlockHandler>();
        services.AddScoped<IAuditTrailEventHandler, PaymentProtectionAuditTrailEventHandler>();
    }
}
