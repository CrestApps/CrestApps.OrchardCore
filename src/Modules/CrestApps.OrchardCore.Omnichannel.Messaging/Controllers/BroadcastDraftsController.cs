using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Outreach;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Controllers;

/// <summary>
/// Sends or deletes a broadcast that was kept as a draft.
/// </summary>
[Admin]
public sealed class BroadcastDraftsController : Controller
{
    private readonly IMessagingBroadcastManager _broadcasts;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="BroadcastDraftsController"/> class.
    /// </summary>
    /// <param name="broadcasts">The broadcasts.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public BroadcastDraftsController(
        IMessagingBroadcastManager broadcasts,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<BroadcastDraftsController> htmlLocalizer)
    {
        _broadcasts = broadcasts;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Queues a draft. What was true when it was written is checked again, and a draft from a recipe is checked for the
    /// first time: a broadcast is sent later, with nobody signed in to check.
    /// </summary>
    /// <param name="id">The id of the broadcast.</param>
    /// <param name="endpoints">The addresses it can be sent from.</param>
    /// <param name="channels">The channels.</param>
    /// <param name="contacts">Finds contacts.</param>
    /// <param name="workspace">Knows which conversations the user can write in.</param>
    /// <param name="audiences">The audiences it can go to.</param>
    /// <param name="bulkSendChecks">Know which addresses can send bulk mail.</param>
    [HttpPost]
    [Admin("messaging/broadcasts/{id}/send", "MessagingBroadcastsSend")]
    public async Task<IActionResult> Send(
        string id,
        [FromServices] IOmnichannelChannelEndpointManager endpoints,
        [FromServices] IMessagingChannelResolver channels,
        [FromServices] MessagingContactSearch contacts,
        [FromServices] MessagingWorkspaceBuilder workspace,
        [FromServices] IEnumerable<IOutreachAudienceProvider> audiences,
        [FromServices] IEnumerable<IBulkSendCheck> bulkSendChecks)
    {
        var (broadcast, problem) = await FindAsync(id);

        if (broadcast is null)
        {
            return problem;
        }

        var endpoint = await endpoints.GetByServiceAddressAsync(broadcast.Channel, broadcast.ServiceAddress, HttpContext.RequestAborted);

        if (endpoint is null || string.IsNullOrWhiteSpace(broadcast.Body))
        {
            return await RefuseAsync(H["The broadcast can't be sent: its sending address doesn't exist any more, or it has no message."]);
        }

        if (!string.IsNullOrEmpty(broadcast.AudienceProvider))
        {
            var audience = audiences.FirstOrDefault(candidate => string.Equals(candidate.Name, broadcast.AudienceProvider, StringComparison.Ordinal));

            if (audience is null ||
                !audience.Supports(broadcast.Channel) ||
                !await audience.CanSendAsync(User, HttpContext.RequestAborted) ||
                await audience.FindAsync(broadcast.AudienceId, HttpContext.RequestAborted) is not { IsAvailable: true })
            {
                return await RefuseAsync(H["The broadcast can't be sent: its audience can't be sent to."]);
            }
        }
        else
        {
            var check = await MessagingRecipientRules.CheckAsync(
                endpoints, channels, contacts, workspace, User, endpoint.ItemId, recipientsText: null, broadcast.Recipients, HttpContext.RequestAborted);

            if (check.Recipients.Count == 0)
            {
                return await RefuseAsync(H["The broadcast can't be sent: it has no recipients."]);
            }

            if (check.InvalidAddresses.Count + check.UnlistedAddresses.Count > 0)
            {
                return await RefuseAsync(H["The broadcast can't be sent: these addresses aren't valid: {0}", string.Join(", ", check.InvalidAddresses.Concat(check.UnlistedAddresses))]);
            }

            if (check.UnreachableRecipients.Count > 0)
            {
                return await RefuseAsync(H["The broadcast can't be sent: these recipients already have a conversation you can't send on, handled by a colleague or another queue: {0}", string.Join(", ", check.UnreachableRecipients)]);
            }
        }

        if (await bulkSendChecks.FindProblemAsync(broadcast.Channel, endpoint.Value, HttpContext.RequestAborted) is { } bulkProblem)
        {
            return await RefuseAsync(H["The broadcast can't be sent: {0}", bulkProblem]);
        }

        broadcast.Status = MessagingBroadcastStatus.Queued;

        await _broadcasts.UpdateAsync(broadcast, cancellationToken: HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The broadcast was queued and is sent in the background."]);

        return RedirectToList();
    }

    /// <summary>
    /// Deletes a draft.
    /// </summary>
    /// <param name="id">The id of the broadcast.</param>
    [HttpPost]
    [Admin("messaging/broadcasts/{id}/delete", "MessagingBroadcastsDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        var (broadcast, problem) = await FindAsync(id);

        if (broadcast is null)
        {
            return problem;
        }

        await _broadcasts.DeleteAsync(broadcast, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The draft was deleted."]);

        return RedirectToList();
    }

    private async Task<(MessagingBroadcast Broadcast, IActionResult Problem)> FindAsync(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MessagingPermissions.SendGroupMessages))
        {
            return (null, Forbid());
        }

        if (await _broadcasts.FindByIdAsync(id, HttpContext.RequestAborted) is not { } broadcast)
        {
            return (null, NotFound());
        }

        return broadcast.Status == MessagingBroadcastStatus.Draft
            ? (broadcast, null)
            : (null, await RefuseAsync(H["This broadcast isn't a draft any more."]));
    }

    private async Task<IActionResult> RefuseAsync(LocalizedHtmlString reason)
    {
        await _notifier.ErrorAsync(reason);

        return RedirectToList();
    }

    private RedirectToActionResult RedirectToList()
        => RedirectToAction("Index", "Broadcasts");
}
