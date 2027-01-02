using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Taxation;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Files payroll forms through Tax E-Filing: the filings as documents, with their JSON format, so the manual channel and
/// any channel a pack adds can file them.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(TaxationConstants.Feature.EFiling)]
public sealed class PayrollEFilingStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEFileTargetProvider<PayrollFilingEFileTargetProvider>();
        services.AddEFileFormat<PayrollFilingJsonEFileFormat>();
    }
}
