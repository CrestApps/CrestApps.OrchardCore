using System.Globalization;
using System.Net;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// Tells the holder of a certificate, through Orchard Core's Notifications, when it is checked, when it is turned down
/// (with the reason), when it is about to expire and when it expired, whatever recorded or issued it. Each kind of notice
/// has its own notification type, so a person picks how each reaches them, and links to their own certificates.
/// </summary>
internal sealed class CertificateHolderNotifier : ICertificationRecordObserver, ICertificationExpiryObserver
{
    private readonly CertificateHolderUsers _holders;
    private readonly INotificationService _notifications;
    private readonly UserManager<IUser> _userManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificateHolderNotifier"/> class.
    /// </summary>
    /// <param name="holders">Names the users who hold a certificate.</param>
    /// <param name="notifications">The notification service.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CertificateHolderNotifier(
        CertificateHolderUsers holders,
        INotificationService notifications,
        UserManager<IUser> userManager,
        IStringLocalizer<CertificateHolderNotifier> stringLocalizer)
    {
        _holders = holders;
        _notifications = notifications;
        _userManager = userManager;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task VerifiedAsync(CertificationRecordContext context, CancellationToken cancellationToken = default)
    {
        var name = NameOf(context.Certification);

        return NotifyAsync(
            context.Record,
            SkillsConstants.NotificationTypes.CertificateVerified,
            S["Your {0} certificate is checked", name],
            S["Your {0} certificate was checked and now counts.", name],
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task RejectedAsync(CertificationRecordContext context, CancellationToken cancellationToken = default)
    {
        var name = NameOf(context.Certification);

        return NotifyAsync(
            context.Record,
            SkillsConstants.NotificationTypes.CertificateRejected,
            S["Your {0} certificate was not accepted", name],
            S["Your {0} certificate was not accepted, so it doesn't count. Reason: {1}", name, context.Record.RejectedReason ?? string.Empty],
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task ExpiringAsync(CertificationRecord record, Certification certification, int daysBefore, CancellationToken cancellationToken = default)
    {
        var name = NameOf(certification);

        // The reminder offset reached is not the days left (a certificate added late reaches its offsets at once), so
        // the notice names the last valid day, a plain date that no time zone shifts.
        if (record.ExpiresOn is not { } expiresOn)
        {
            return Task.CompletedTask;
        }

        var lastDay = expiresOn.ToString("D", CultureInfo.CurrentCulture);

        return NotifyAsync(
            record,
            SkillsConstants.NotificationTypes.CertificateExpiring,
            S["Your {0} certificate expires soon", name],
            S["Your {0} certificate is valid until {1}. Renew it, then add the new certificate on 'My certificates' so it is checked in time.", name, lastDay],
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task ExpiredAsync(CertificationRecord record, Certification certification, CancellationToken cancellationToken = default)
    {
        var name = NameOf(certification);

        return NotifyAsync(
            record,
            SkillsConstants.NotificationTypes.CertificateExpired,
            S["Your {0} certificate expired", name],
            S["Your {0} certificate expired and no longer counts. Add the renewed certificate on 'My certificates'.", name],
            cancellationToken);
    }

    private async Task NotifyAsync(CertificationRecord record, string type, string subject, string body, CancellationToken cancellationToken)
    {
        foreach (var userId in await _holders.GetUserIdsAsync(record, cancellationToken))
        {
            if (await _userManager.FindByIdAsync(userId) is not { } user)
            {
                continue;
            }

            await _notifications.SendAsync(user, new NotificationMessage
            {
                Subject = subject,

                // Notifications shows a summary as HTML: a certification name or a reason is shown as written.
                Summary = WebUtility.HtmlEncode(body),
                TextBody = body,
                Type = type,
                ReferenceId = record.ItemId,
                Url = SkillsConstants.MyCertificatesUrl,
            }, cancellationToken);
        }
    }

    private string NameOf(Certification certification)
        => string.IsNullOrEmpty(certification?.Name) ? S["certification"] : certification.Name;
}
