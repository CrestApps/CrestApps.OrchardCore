using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Notifications;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Adds a notification type per kind of follow-up, so people choose how each kind reaches them.
/// </summary>
internal sealed class FollowUpNotificationTypesConfiguration : IConfigureOptions<NotificationTypeOptions>
{
    private readonly FollowUpKindOptions _kinds;

    public FollowUpNotificationTypesConfiguration(IOptions<FollowUpKindOptions> kinds)
    {
        _kinds = kinds.Value;
    }

    public void Configure(NotificationTypeOptions options)
    {
        foreach (var kind in _kinds.Kinds.Values)
        {
            var name = FollowUpsConstants.NotificationType(kind.Name);

            if (options.Types.ContainsKey(name))
            {
                continue;
            }

            options.Add(
                name,
                kind.DisplayName ?? LocalizationSource.Create<FollowUpNotificationTypesConfiguration>("Follow-ups"),
                type => type.Description = kind.Description ?? LocalizationSource.Create<FollowUpNotificationTypesConfiguration>("Follow-ups of this kind that are sent to you."));
        }
    }
}
