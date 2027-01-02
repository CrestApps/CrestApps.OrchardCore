using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(CommerceConstants.Features.Webhooks)]
public sealed class EstimateWebhooksStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IEstimateObserver, EstimateWebhookObserver>();
        services.AddWebhookEvent(InvoicingConstants.WebhookEvents.EstimateSent, "Estimate sent", "Invoicing");
        services.AddWebhookEvent(InvoicingConstants.WebhookEvents.EstimateAccepted, "Estimate accepted", "Invoicing");
        services.AddWebhookEvent(InvoicingConstants.WebhookEvents.EstimateDeclined, "Estimate declined", "Invoicing");
        services.AddWebhookEvent(InvoicingConstants.WebhookEvents.EstimateExpired, "Estimate expired", "Invoicing");
        services.AddWebhookEvent(InvoicingConstants.WebhookEvents.EstimateConverted, "Estimate invoiced", "Invoicing");
        services.AddWebhookEvent(InvoicingConstants.WebhookEvents.EstimateSectionConverted, "Estimate section converted", "Invoicing");
    }
}
