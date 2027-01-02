using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Billing;

/// <summary>
/// The bridge to Agreement Billing and Invoicing: fixed-price milestones billed through the project's agreement, and work not
/// invoiced keeping the project from closing.
/// </summary>
[Feature(ProjectsConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ProjectMilestoneBillingService>();
        services.AddProjectObserver<ProjectMilestoneBillingObserver>();
        services.AddProjectCloseCheck<ProjectUnbilledCloseCheck>();
        services.AddInvoiceGroupingPolicy<ProjectInvoiceGroupingPolicy>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<BillableItem>, ProjectBillableItemHandler>());
    }
}
