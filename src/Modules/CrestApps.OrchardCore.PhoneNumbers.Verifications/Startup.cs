using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.PhoneNumbers.Core;
using CrestApps.OrchardCore.PhoneNumbers.Core.Models;
using CrestApps.OrchardCore.PhoneNumbers.Core.Permissions;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Drivers;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Handlers;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Indexes;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Jobs;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Migrations;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Models;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Reports;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Reports.DataSources;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Services;
using CrestApps.OrchardCore.Reports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.PhoneNumbers.Verifications;

/// <summary>
/// Registers the core Phone Number Verifications services and infrastructure.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IPhoneNumberVerificationManager, DefaultPhoneNumberVerificationManager>();

        services.AddSiteDisplayDriver<PhoneNumberVerificationsSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PhoneNumberVerificationsConstants.SettingsGroupIds.Verifications, PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings);
        services.AddDisplayDriver<PhoneNumberVerificationRecord, PhoneNumberVerificationRecordDisplayDriver>();
        services.AddNavigationProvider<PhoneNumberVerificationsAdminMenu>();
        services.AddPermissionProvider<PhoneNumberVerificationsPermissionProvider>();
        services.AddContactMethods();
        services.AddScoped<IPhoneNumberVerificationQueueProcessor, PhoneNumberVerificationQueueProcessor>();
        services.AddScoped<PhoneNumberVerificationRecordsService>();
        services.AddSingleton<IPhoneNumberVerificationRequestDelayer, DefaultPhoneNumberVerificationRequestDelayer>();

        services.AddContentPart<PhoneNumberVerificationPart>()
            .UseDisplayDriver<PhoneNumberVerificationPartDisplayDriver>();

        services.AddIndexProvider<PhoneNumberVerificationPartIndexProvider>();
        services.AddDataMigration<PhoneNumberVerificationsMigrations>();

        services.AddJob<PhoneNumberRevalidationJob>(PhoneNumberRevalidationJob.Name, PhoneNumberRevalidationJob.Describe)
            .ReplaceBackgroundTask(PhoneNumberRevalidationJob.Name, "CrestApps.OrchardCore.PhoneNumbers.Verifications.BackgroundTasks.PhoneNumberRevalidationBackgroundTask");
    }
}

/// <summary>
/// Registers the shared Reports area integration for phone number verification reporting.
/// </summary>
[RequireFeatures(ReportsConstants.Feature)]
public sealed class ReportsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddReport<PhoneNumberVerificationReportProvider>();
    }
}

/// <summary>
/// Exposes the phone number verification records as a data source of Orchard Core, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<PhoneNumberVerificationsReportDataSet>()
            .AddDataSource<PhoneNumberVerificationReportDataSource>();
    }
}

/// <summary>
/// Registers the AbstractAPI phone number verification provider.
/// </summary>
[Feature(PhoneNumberVerificationsConstants.Features.AbstractApi)]
public sealed class AbstractApiStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AbstractApiStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AbstractApiStartup(IStringLocalizer<AbstractApiStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddHttpClient(nameof(AbstractApiPhoneNumberVerificationProvider))
            .AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());

        services.AddPhoneNumberVerificationProvider<AbstractApiPhoneNumberVerificationProvider, AbstractApiPhoneNumberVerificationSettings>(
            PhoneNumberVerificationsConstants.Providers.AbstractApi,
            options =>
            {
                options.DisplayName = S["AbstractAPI"];
                options.Description = S["Verifies phone numbers using the AbstractAPI Phone Validation service."];
            });

        services.AddSiteDisplayDriver<AbstractApiPhoneNumberVerificationSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PhoneNumberVerificationsConstants.SettingsGroupIds.Verifications, PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings);
    }
}

/// <summary>
/// Registers the Veriphone phone number verification provider.
/// </summary>
[Feature(PhoneNumberVerificationsConstants.Features.Veriphone)]
public sealed class VeriphoneStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="VeriphoneStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public VeriphoneStartup(IStringLocalizer<VeriphoneStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddHttpClient(nameof(VeriphonePhoneNumberVerificationProvider))
            .AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());

        services.AddPhoneNumberVerificationProvider<VeriphonePhoneNumberVerificationProvider, VeriphonePhoneNumberVerificationSettings>(
            PhoneNumberVerificationsConstants.Providers.Veriphone,
            options =>
            {
                options.DisplayName = S["Veriphone"];
                options.Description = S["Verifies phone numbers using the Veriphone phone number validation service."];
            });

        services.AddSiteDisplayDriver<VeriphonePhoneNumberVerificationSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PhoneNumberVerificationsConstants.SettingsGroupIds.Verifications, PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings);
    }
}

/// <summary>
/// Registers the Twilio Lookup phone number verification provider.
/// </summary>
[Feature(PhoneNumberVerificationsConstants.Features.Twilio)]
public sealed class TwilioStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TwilioStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TwilioStartup(IStringLocalizer<TwilioStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddHttpClient(nameof(TwilioPhoneNumberVerificationProvider))
            .AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());

        services.AddPhoneNumberVerificationProvider<TwilioPhoneNumberVerificationProvider, TwilioPhoneNumberVerificationSettings>(
            PhoneNumberVerificationsConstants.Providers.Twilio,
            options =>
            {
                options.DisplayName = S["Twilio"];
                options.Description = S["Verifies phone numbers using the Twilio Lookup service."];
            });

        services.AddSiteDisplayDriver<TwilioPhoneNumberVerificationSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PhoneNumberVerificationsConstants.SettingsGroupIds.Verifications, PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings);
    }
}

/// <summary>
/// Registers automatic verification for Omnichannel contact content items.
/// </summary>
[RequireFeatures(OmnichannelConstants.Features.Managements)]
public sealed class OmnichannelContactVerificationStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContactMethods();
        services.AddScoped<IContentHandler, OmnichannelContactPhoneNumberVerificationHandler>();
    }
}
