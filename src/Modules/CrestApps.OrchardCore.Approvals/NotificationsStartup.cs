using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Makes Orchard's notification center the approver's inbox: two notification types each person chooses delivery
/// for, and the observer that sends and removes the notices.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddNotificationType(
            ApprovalsConstants.ApprovalNotificationType,
            LocalizationSource.Create<NotificationsStartup>("Approvals to decide"),
            type => type.Description = LocalizationSource.Create<NotificationsStartup>("When someone asks for your approval."));
        services.AddNotificationType(
            ApprovalsConstants.DecisionNotificationType,
            LocalizationSource.Create<NotificationsStartup>("Approval decisions"),
            type => type.Description = LocalizationSource.Create<NotificationsStartup>("When a request you made is approved or rejected."));
        services.AddApprovalObserver<ApprovalNotificationObserver>();
    }
}
