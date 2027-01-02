using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// With Notifications on, the account's manager hears when an agreement passes 80% and 100% of its hours or is about to
/// end.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class AgreementNotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAgreementObserver, AgreementAccountManagerNotifier>();
        services.AddScoped<IAgreementShapeReportObserver, AgreementShapeReportNotifier>();
        services.AddNotificationType(
            AgreementsConstants.NotificationTypes.Hours,
            LocalizationSource.Create<AgreementNotificationsStartup>("Agreement hours"),
            type => type.Description = LocalizationSource.Create<AgreementNotificationsStartup>("When an agreement of an account you manage has used 80% or all of its hours."));
        services.AddNotificationType(
            AgreementsConstants.NotificationTypes.Ending,
            LocalizationSource.Create<AgreementNotificationsStartup>("Agreements ending"),
            type => type.Description = LocalizationSource.Create<AgreementNotificationsStartup>("When an agreement of an account you manage is about to end."));
    }
}
