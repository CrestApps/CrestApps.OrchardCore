using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Drivers;
using CrestApps.OrchardCore.TaxBandits.Navigation;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TaxBandits;

/// <summary>
/// Registers TaxBandits as a filing channel of Tax E-Filing for the federal payroll returns, with its settings and the
/// employer's card.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        // The hosts are fixed. A call that saves or sends a return is never repeated on its own: only the calls that read are.
        services.AddEgressGuardedHttpClient(TaxBanditsConstants.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(150))
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.DisableForUnsafeHttpMethods();
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(60);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(140);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(120);
            });

        services.AddMemoryCache();
        services.AddScoped<TaxBanditsKeysReader>();
        services.AddScoped<TaxBanditsClient>();
        services.AddScoped<TaxBanditsRecipientReader>();
        services.AddScoped<TaxBanditsStatementSender>();
        services.AddScoped<TaxBanditsCorrectionReader>();
        services.AddScoped<TaxBanditsStateDetailReader>();
        services.AddEFileFormat<TaxBanditsEFileFormat>();
        services.AddEFileTransport<TaxBanditsEFileTransport>();
        services.AddTaxBanditsStateCopies();

        services.AddSiteDisplayDriver<TaxBanditsSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(TaxBanditsConstants.SettingsGroupId, TaxBanditsPermissions.ManageTaxBanditsSettings);
        services.AddDisplayDriver<Employer, TaxBanditsEmployerDisplayDriver>();
        services.AddDisplayDriver<PayrollFiling, TaxBanditsStateCopiesDisplayDriver>();
        services.AddDisplayDriver<EFileSubmissionRequest, TaxBanditsSubmissionDisplayDriver>();
        services.AddDisplayDriver<EFileSubmissionRequest, TaxBanditsCorrectionDisplayDriver>();
        services.AddPermissionProvider<TaxBanditsPermissionProvider>();
        services.AddNavigationProvider<TaxBanditsAdminMenu>();
    }
}
