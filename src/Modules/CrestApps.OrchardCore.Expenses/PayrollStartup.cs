using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Integrations;
using CrestApps.OrchardCore.Payroll;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// With Payroll on, what approved expense reports owe their people is a pay input on the reimbursement pay code.
/// </summary>
[RequireFeatures(PayrollConstants.Features.Payroll)]
public sealed class PayrollStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPayInputSource<ExpenseReimbursementPayInputSource>();
    }
}
