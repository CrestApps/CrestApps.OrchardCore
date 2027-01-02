using CrestApps.OrchardCore.Commerce.Webhooks;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Tells webhooks about stock when the Commerce Webhooks feature is on.
/// </summary>
[RequireFeatures(CommerceConstants.Features.Webhooks)]
public sealed class WebhooksStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IStockLevelHandler, StockWebhookHandler>();
        services.AddWebhookEvent(CommerceWebhookEvents.StockChanged, "Stock changed", "Stock");
        services.AddWebhookEvent(CommerceWebhookEvents.StockLow, "Stock running low", "Stock");
        services.AddWebhookEvent(CommerceWebhookEvents.StockSoldOut, "Stock sold out", "Stock");
    }
}
