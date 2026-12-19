using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using CrestApps.OrchardCore.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Approvals.Core.Services;

/// <summary>
/// The approver's inbox is Orchard's notification center: a new request notifies each approver (the
/// <see cref="ApprovalsConstants.ApprovalNotificationType"/> type, linking to the request), a decision removes the
/// open notices of the request and tells the requester. No amount is put in a notice.
/// </summary>
public sealed class ApprovalNotificationObserver : IApprovalObserver
{
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalNotificationObserver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, for the approval rules (which tell this observer, so they are
    /// taken when needed), the notification services and the user store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalNotificationObserver(IServiceProvider serviceProvider, IStringLocalizer<ApprovalNotificationObserver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the page an approver opens a request on, application-relative.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The URL.</returns>
    public static string RequestUrl(ApprovalRequest request)
        => "~/Admin/approvals/decide/" + request.ItemId;

    // Approve and Reject links, each signed for this approver and used once, so an e-mailed notice decides from the
    // inbox; the link opens a page that asks to confirm. Left out when the settings say so or no absolute URL can be made.
    private async Task AddDecisionLinksAsync(NotificationMessage message, ApprovalRequest request, string userId)
    {
        if (_serviceProvider.GetService<ApprovalDecisionLinks>() is not { } links
            || _serviceProvider.GetService<SiteUrlGenerator>() is not { } urls
            || (_serviceProvider.GetService<ISiteService>() is { } siteService && !(await siteService.GetSettingsAsync<ApprovalsSettings>()).SendDecisionLinks))
        {
            return;
        }

        var approve = await urls.GetUrlAsync(ApprovalsConstants.DecisionLinkRouteName, new { token = await links.CreateTokenAsync(request, userId, ApprovalDecisionKind.Approve) });
        var reject = await urls.GetUrlAsync(ApprovalsConstants.DecisionLinkRouteName, new { token = await links.CreateTokenAsync(request, userId, ApprovalDecisionKind.Reject) });

        if (string.IsNullOrEmpty(approve) || string.IsNullOrEmpty(reject))
        {
            return;
        }

        message.TextBody = string.Join(Environment.NewLine, S["Approve: {0}", approve].Value, S["Reject: {0}", reject].Value, S["Or open the request to approve or reject it."].Value);
        message.HtmlBody = S["<p><a href=\"{0}\">Approve</a> &middot; <a href=\"{1}\">Reject</a></p><p>Or open the request to approve or reject it.</p>", System.Net.WebUtility.HtmlEncode(approve), System.Net.WebUtility.HtmlEncode(reject)];
    }

    /// <inheritdoc />
    public async Task OnChangedAsync(ApprovalChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var notifications = _serviceProvider.GetService<INotificationService>();
        var userManager = _serviceProvider.GetService<UserManager<IUser>>();

        if (notifications is null || userManager is null)
        {
            return;
        }

        var request = change.Request;

        // A new request, or the next stage of one: its approvers are asked, and the last stage's notices go.
        if (change.Kind is ApprovalChangeKind.Requested or ApprovalChangeKind.StageApproved)
        {
            if (change.Kind == ApprovalChangeKind.StageApproved && _serviceProvider.GetService<INotificationManager>() is { } stageNotices)
            {
                await stageNotices.DeleteAsync(new NotificationFilter
                {
                    Type = ApprovalsConstants.ApprovalNotificationType,
                    ReferenceId = request.ItemId,
                }, cancellationToken);
            }

            foreach (var userId in await _serviceProvider.GetRequiredService<IApprovalService>().GetApproverUserIdsAsync(request, cancellationToken))
            {
                if (await userManager.FindByIdAsync(userId) is { } user)
                {
                    var message = new NotificationMessage
                    {
                        Subject = S["Approval asked: {0}", request.Title],
                        Summary = S["{0} asks for your approval under {1}.", request.RequesterName ?? S["A workflow"].Value, request.PolicyTitle],
                        TextBody = S["Open the request to approve or reject it."],
                        Url = RequestUrl(request),
                        Type = ApprovalsConstants.ApprovalNotificationType,
                        ReferenceId = request.ItemId,
                    };

                    await AddDecisionLinksAsync(message, request, userId);
                    await notifications.SendAsync(user, message, cancellationToken);
                }
            }

            return;
        }

        if (change.Kind is not (ApprovalChangeKind.Approved or ApprovalChangeKind.Rejected or ApprovalChangeKind.Canceled))
        {
            return;
        }

        // A decided request leaves no open notice behind.
        if (_serviceProvider.GetService<INotificationManager>() is { } manager)
        {
            await manager.DeleteAsync(new NotificationFilter
            {
                Type = ApprovalsConstants.ApprovalNotificationType,
                ReferenceId = request.ItemId,
            }, cancellationToken);
        }

        if (change.Kind != ApprovalChangeKind.Canceled && request.RequesterUserId is not null && await userManager.FindByIdAsync(request.RequesterUserId) is { } requester)
        {
            await notifications.SendAsync(requester, new NotificationMessage
            {
                Subject = change.Kind == ApprovalChangeKind.Approved ? S["Approved: {0}", request.Title] : S["Rejected: {0}", request.Title],
                Summary = change.Kind == ApprovalChangeKind.Approved
                    ? S["Your request was approved."]
                    : S["{0} rejected your request: {1}", change.Actor ?? string.Empty, change.Decision?.Note ?? string.Empty],
                Url = string.IsNullOrEmpty(request.SubjectUrl) ? RequestUrl(request) : request.SubjectUrl,
                Type = ApprovalsConstants.DecisionNotificationType,
                ReferenceId = request.ItemId,
            }, cancellationToken);
        }
    }
}
