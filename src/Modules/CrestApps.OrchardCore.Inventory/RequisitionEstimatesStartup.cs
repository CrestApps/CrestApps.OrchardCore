using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Turns the hardware section of an accepted estimate into a purchase requisition, when Estimates is on.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class RequisitionEstimatesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddEstimateConversionTarget<RequisitionEstimateConversionTarget>();
}
