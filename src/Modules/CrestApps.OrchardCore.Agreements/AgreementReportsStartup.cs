using CrestApps.OrchardCore.Agreements.Reports;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// With Reports on, the agreement reports under Reports: the hours of each agreement and when they run out, and the
/// burn-down of its hours against an even pace.
/// </summary>
[RequireFeatures(ReportsConstants.Feature)]
public sealed class AgreementReportsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<AgreementReportData>();
        services.AddDisplayDriver<ReportFilter, AgreementReportFilterDisplayDriver>();
        services
            .AddReport<AgreementUsageReport>()
            .AddReport<AgreementBurnDownReport>();
    }
}
