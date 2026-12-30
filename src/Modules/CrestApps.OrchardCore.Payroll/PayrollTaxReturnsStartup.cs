using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Taxation;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Gives the income tax withheld to a state's combined sales and withholding return.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(TaxationConstants.Feature.Returns)]
public sealed class PayrollTaxReturnsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddTaxReturnDataProvider<PayrollTaxReturnDataProvider>();
}
