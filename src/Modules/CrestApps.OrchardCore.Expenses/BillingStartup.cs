using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Billing;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Expense Billing: approved billable expenses become billable items for billing review, once each.
/// </summary>
[Feature(ExpensesConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ExpenseBiller>();
        services.AddExpenseObserver<ExpenseBillingObserver>();
        services.AddBillableItemSource(
            ExpensesConstants.BillableSourceType,
            LocalizationSource.Create<BillingStartup>("Expenses"),
            LocalizationSource.Create<BillingStartup>("Expenses (approved rebillable expenses)"));
    }
}
