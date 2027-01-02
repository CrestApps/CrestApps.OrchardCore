using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.OutboundRules.ContentTransfer;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Endpoints;
using CrestApps.OrchardCore.OutboundRules.Migrations;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Registers the gate every outbound call and text passes, with the platform's rules, the decisions it keeps, and who
/// may see and change them.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The site's configuration.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(OutboundRulesConstants.CollectionName));
        services.Configure<OutboundRulesOptions>(_shellConfiguration.GetSection(OutboundRulesOptions.SectionName));

        services.AddOutboundRules();
        services.AddTenantRemoteAddressProtector();

        services
            .AddDataMigration<OutboundDecisionMigrations>()
            .AddIndexProvider<OutboundDecisionIndexProvider>()
            .AddDataMigration<ReassignedNumberMigrations>()
            .AddIndexProvider<ReassignedNumberIndexProvider>();
        services.AddRetentionPolicy<OutboundDecisionRetentionPolicy>();
        services.AddRetentionPolicy<ReassignedNumberRetentionPolicy>();
        services.AddPersonalDataContributor<OutboundDecisionPersonalDataContributor>();
        services.AddPermissionProvider<OutboundRulesPermissionsProvider>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddOutboundOverrideEndpoint();
}
