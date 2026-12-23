using CrestApps.OrchardCore.Banking.AchOrigination.Reports;
using CrestApps.OrchardCore.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Adds the ACH return rates report.
/// </summary>
[Feature(AchOriginationConstants.Features.AchOrigination)]
[RequireFeatures(ReportsConstants.Feature)]
public sealed class ReportsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddReport<AchReturnRatesReport>();
    }
}
