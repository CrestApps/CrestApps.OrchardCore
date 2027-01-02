using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Drivers;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Lets shoppers ask to hear when a sold-out product is back, and emails them when it is.
/// </summary>
[Feature(InventoryConstants.Features.StockAlerts)]
public sealed class StockAlertsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<StockAlertMigrations>()
            .AddIndexProvider<StockAlertIndexProvider>();
        services.AddScoped<StockAlertService>();
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(StockAlertService.EmailKind, LocalizationSource.Create<StockAlertsStartup>("Back in stock"), LocalizationSource.Create<StockAlertsStartup>("{{ StockItem.Title }} and {{ ProductUrl }}."));
        services.AddScoped<IStockLevelHandler, BackInStockAlertHandler>();
        services.AddScoped<CrestApps.OrchardCore.Customers.PersonalData.ICommercePersonalDataContributor, StockAlertPersonalDataContributor>();
        services.AddContentPart<ProductPart>()
            .UseDisplayDriver<StockAlertDisplayDriver>();
    }
}
