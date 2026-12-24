using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The default <see cref="IFollowUpNoticeSender"/>: a site user is told through Orchard's notifications, as the
/// follow-up kind's notification type, and anyone else gets an e-mail of the kind's e-mail kind at the address their
/// party has.
/// </summary>
public sealed class FollowUpNoticeSender : IFollowUpNoticeSender
{
    private readonly INotificationService _notificationService;
    private readonly UserManager<IUser> _userManager;
    private readonly IPartyDirectory _partyDirectory;
    private readonly ITemplatedEmailSender _emailSender;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpNoticeSender"/> class.
    /// </summary>
    /// <param name="notificationServices">The notification service, when the Notifications feature is on; none otherwise.</param>
    /// <param name="userManagers">The user manager, when the Users feature is on; none otherwise.</param>
    /// <param name="partyDirectories">The party directory, when a feature registers it; none otherwise.</param>
    /// <param name="emailSenders">The templated e-mail sender.</param>
    public FollowUpNoticeSender(
        IEnumerable<INotificationService> notificationServices,
        IEnumerable<UserManager<IUser>> userManagers,
        IEnumerable<IPartyDirectory> partyDirectories,
        IEnumerable<ITemplatedEmailSender> emailSenders)
    {
        _notificationService = notificationServices?.FirstOrDefault();
        _userManager = userManagers?.FirstOrDefault();
        _partyDirectory = partyDirectories?.FirstOrDefault();
        _emailSender = emailSenders?.FirstOrDefault();
    }

    /// <inheritdoc/>
    public async Task<bool> SendAsync(FollowUpNotice notice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notice);
        ArgumentNullException.ThrowIfNull(notice.FollowUp);

        var followUp = notice.FollowUp;
        var recipient = followUp.Recipient;

        if (recipient.IsEmpty)
        {
            return false;
        }

        if (string.Equals(recipient.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase))
        {
            if (_notificationService is null || _userManager is null || await _userManager.FindByIdAsync(recipient.Id) is not { } user)
            {
                return false;
            }

            await _notificationService.SendAsync(user, new NotificationMessage
            {
                Subject = notice.Subject,
                Summary = notice.Summary,
                TextBody = notice.Text,
                HtmlBody = notice.Html,
                IsHtmlPreferred = !string.IsNullOrEmpty(notice.Html),
                Url = notice.Url,
                Type = FollowUpsConstants.NotificationType(followUp.Kind),
                ReferenceId = followUp.ItemId,
            }, cancellationToken);

            return true;
        }

        if (_partyDirectory is null || _emailSender is null)
        {
            return false;
        }

        var contact = await _partyDirectory.GetContactInfoAsync(recipient, cancellationToken);

        if (!EmailAddresses.IsUsable(contact?.Email))
        {
            return false;
        }

        return await _emailSender.SendAsync(new TemplatedEmail
        {
            Kind = FollowUpsConstants.EmailKind(followUp.Kind),
            To = EmailAddresses.Normalize(contact.Email),
            Reference = followUp.Subject.ToString(),
            Source = followUp.Subject,
            Models = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["FollowUp"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["Kind"] = followUp.Kind,
                    ["Subject"] = followUp.Subject.ToString(),
                    ["RecipientName"] = contact.Name,
                    ["Data"] = followUp.Data,
                },
            },
        }, _ => Task.FromResult(new TemplatedEmailContent
        {
            Subject = notice.Subject,
            Text = notice.Text ?? notice.Summary,
            Html = notice.Html,
        }), cancellationToken);
    }
}
