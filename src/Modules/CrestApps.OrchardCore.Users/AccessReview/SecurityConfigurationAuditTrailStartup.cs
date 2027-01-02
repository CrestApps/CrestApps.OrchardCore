using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// Records role, feature and settings changes in the Audit Trail, with the Access Review, when the Audit Trail is on.
/// </summary>
[Feature(UsersConstants.Feature.AccessReview)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class SecurityConfigurationAuditTrailStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, SecurityConfigurationAuditTrailEvents>();
        services.TryAddScoped<SecurityConfigurationAuditTrailRecorder>();
        services.TryAddScoped<SecurityConfigurationAuditTrailHandler>();
        services.AddLazy<IRoleService>();
        services.AddScoped<IRoleCreatedEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddScoped<IRoleUpdatedEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddScoped<IRoleRemovedEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddScoped<IFeatureEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddDisplayDriver<ISite, SiteSettingsAuditTrailDisplayDriver>();
    }
}
