using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.AuditTrail;

/// <summary>
/// Records expense report changes in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, ExpensesAuditTrailEvents>();
        services.TryAddScoped<ExpenseReportAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ExpenseReport>, ExpenseReportAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ExpenseReportAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IExpenseObserver, ExpenseReportAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ExpenseReportAuditTrailHandler>()));
    }
}
