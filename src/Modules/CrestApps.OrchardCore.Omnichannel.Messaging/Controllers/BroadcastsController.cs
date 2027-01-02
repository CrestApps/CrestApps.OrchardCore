using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;
using CrestApps.OrchardCore.Outreach;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Controllers;

/// <summary>
/// Composes and lists broadcasts (one composer, many recipients, each getting the message on their own) on any
/// messaging channel that supports them. A broadcast opens no conversation; one opens when a recipient replies.
/// </summary>
[Admin]
public sealed class BroadcastsController : Controller
{
    private readonly IMessagingBroadcastManager _manager;
    private readonly IOmnichannelChannelEndpointManager _endpointManager;
    private readonly IMessagingChannelResolver _channelResolver;
    private readonly MessagingWorkspaceBuilder _workspaceBuilder;
    private readonly MessagingContactSearch _contactSearch;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<BroadcastCreateViewModel> _createDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IEnumerable<IOutreachAudienceProvider> _audienceProviders;
    private readonly IEnumerable<IBulkSendCheck> _bulkSendChecks;

    private readonly IHtmlLocalizer H;
    private readonly IStringLocalizer S;

    public BroadcastsController(
        IMessagingBroadcastManager manager,
        IOmnichannelChannelEndpointManager endpointManager,
        IMessagingChannelResolver channelResolver,
        MessagingWorkspaceBuilder workspaceBuilder,
        MessagingContactSearch contactSearch,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IDisplayManager<BroadcastCreateViewModel> createDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IEnumerable<IOutreachAudienceProvider> audienceProviders,
        IEnumerable<IBulkSendCheck> bulkSendChecks,
        IHtmlLocalizer<BroadcastsController> htmlLocalizer,
        IStringLocalizer<BroadcastsController> stringLocalizer)
    {
        _manager = manager;
        _endpointManager = endpointManager;
        _channelResolver = channelResolver;
        _workspaceBuilder = workspaceBuilder;
        _contactSearch = contactSearch;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _createDisplayManager = createDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _audienceProviders = audienceProviders;
        _bulkSendChecks = bulkSendChecks;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("messaging/broadcasts", "MessagingBroadcastsIndex")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MessagingPermissions.SendGroupMessages))
        {
            return Forbid();
        }

        var broadcasts = (await _manager.GetAllAsync())
            .OrderByDescending(b => b.CreatedUtc)
            .ToArray();

        // The admin-list tag builds a row per broadcast, in the layout (List or Grid) the site or the user picked.
        return View(new BroadcastListViewModel
        {
            List = new AdminListContext<MessagingBroadcast>
            {
                Source = broadcasts,
            },
        });
    }

    [Admin("messaging/broadcasts/create", "MessagingBroadcastsCreate")]
    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MessagingPermissions.SendGroupMessages))
        {
            return Forbid();
        }

        var model = new BroadcastCreateViewModel();

        await PopulateEndpointsAsync(model);

        model.Editor = await _createDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("messaging/broadcasts/create", "MessagingBroadcastsCreate")]
    public async Task<IActionResult> CreatePost(BroadcastCreateViewModel model, [FromForm(Name = "submit.Draft")] bool isDraft = false)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MessagingPermissions.SendGroupMessages))
        {
            return Forbid();
        }

        // The editor shapes copy the endpoint options, so they are read before the editor is built.
        await PopulateEndpointsAsync(model);

        model.Editor = await _createDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        // An audience, such as a mailing list, goes instead of the recipients picked.
        var (audienceProvider, audienceId) = await AudienceAsync(model.Audience);
        var toAudience = audienceProvider is not null;

        var check = await MessagingRecipientRules.CheckAsync(
            _endpointManager, _channelResolver, _contactSearch, _workspaceBuilder, User, model.EndpointId,
            toAudience ? null : model.RecipientsText, toAudience ? null : model.ContactAddresses, HttpContext.RequestAborted);
        var endpoint = check.Endpoint;
        var channel = check.Channel;
        var recipients = check.Recipients.ToList();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), S["A name is required."]);
        }

        if (endpoint is null || channel is null)
        {
            ModelState.AddModelError(nameof(model.EndpointId), S["Select the address to send from."]);
        }
        else
        {
            if (!channel.Capabilities.SupportsBroadcast)
            {
                ModelState.AddModelError(nameof(model.EndpointId), S["{0} does not support broadcasts.", channel.DisplayName]);
            }

            if (check.InvalidAddresses.Count > 0)
            {
                ModelState.AddModelError(nameof(model.RecipientsText), S["These are not valid {0} addresses: {1}", channel.DisplayName, string.Join(", ", check.InvalidAddresses)]);
            }
            else if (check.UnlistedAddresses.Count > 0)
            {
                ModelState.AddModelError(nameof(model.RecipientsText), channel.Capabilities.AddressesArePhoneNumbers
                    ? S["These numbers are not in your contacts, so they must be in international format, for example +12015550123: {0}", string.Join(", ", check.UnlistedAddresses)]
                    : S["These addresses are not in your contacts and are not valid {0} addresses: {1}", channel.DisplayName, string.Join(", ", check.UnlistedAddresses)]);
            }
        }

        if (string.IsNullOrWhiteSpace(model.Body))
        {
            ModelState.AddModelError(nameof(model.Body), S["A message body is required."]);
        }

        if (!string.IsNullOrEmpty(model.Audience) && !toAudience)
        {
            ModelState.AddModelError(nameof(model.Audience), S["The audience can't be sent to any more. Pick another one."]);
        }
        else if (toAudience && channel is not null)
        {
            if (!audienceProvider.Supports(channel.Name))
            {
                ModelState.AddModelError(nameof(model.Audience), S["{0} can't be sent to on {1}.", audienceProvider.DisplayName, channel.DisplayName]);
            }
        }
        else if (recipients.Count == 0)
        {
            ModelState.AddModelError(nameof(model.RecipientsText), S["At least one recipient is required."]);
        }

        // Every broadcast is bulk mail, to an audience or to the people picked, so the sending address must be able to send
        // it the way mailbox providers require, such as with the one-click unsubscribe headers.
        if (channel is not null && endpoint is not null
            && await _bulkSendChecks.FindProblemAsync(channel.Name, endpoint.Value, HttpContext.RequestAborted) is { } problem)
        {
            ModelState.AddModelError(nameof(model.EndpointId), problem);
        }

        // A recipient who already has a conversation gets the message in it, and that conversation may belong to a
        // colleague or another queue. The broadcast is sent later with nobody signed in to check, so it is checked now.
        if (check.UnreachableRecipients.Count > 0)
        {
            ModelState.AddModelError(nameof(model.RecipientsText), S["These recipients already have a conversation you cannot send on, handled by a colleague or another queue: {0}", string.Join(", ", check.UnreachableRecipients)]);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var agent = await _workspaceBuilder.GetCurrentAgentAsync(User);

        var broadcast = await _manager.NewAsync();
        broadcast.ItemId = UniqueId.GenerateId();
        broadcast.Name = model.Name.Trim();
        broadcast.Channel = channel.Name;
        broadcast.ServiceAddress = endpoint.Value;
        broadcast.Subject = channel.Capabilities.SupportsSubject ? MessagingSubjects.Clean(model.Subject) : null;
        broadcast.Body = model.Body.Trim();
        broadcast.ContactPurpose = model.ContactPurpose;
        broadcast.ContactPurposeSetBy = model.ContactPurposeSetBy;
        broadcast.Recipients = recipients;
        broadcast.AudienceProvider = audienceProvider?.Name;
        broadcast.AudienceId = audienceId;
        broadcast.OwnerAgentId = agent?.ItemId;
        broadcast.Status = isDraft ? MessagingBroadcastStatus.Draft : MessagingBroadcastStatus.Queued;

        await _manager.CreateAsync(broadcast);

        if (isDraft)
        {
            await _notifier.SuccessAsync(H["The broadcast was saved as a draft. Nothing is sent until you send it."]);
        }
        else if (toAudience)
        {
            await _notifier.SuccessAsync(H["The broadcast was queued and will be sent to everyone on {0}.", (await audienceProvider.FindAsync(audienceId, HttpContext.RequestAborted))?.DisplayText]);
        }
        else
        {
            await _notifier.SuccessAsync(H["The broadcast was queued and will be sent to {0} recipient(s).", recipients.Count]);
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateEndpointsAsync(BroadcastCreateViewModel model)
    {
        var options = await _workspaceBuilder.BuildEndpointOptionsAsync(null, model.EndpointId);

        model.Endpoints = options.Items;
        model.EndpointChannels = options.EndpointChannels;
        model.SubjectChannels = MessagingSubjects.GetChannelNames(_channelResolver);

        var audiences = new List<SelectListItem> { new(S["The recipients picked below"], string.Empty, string.IsNullOrEmpty(model.Audience)) };

        foreach (var provider in _audienceProviders.OrderBy(provider => provider.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            // Some audiences, such as mailing lists, are only for the people allowed to send to them.
            if (!await provider.CanSendAsync(User, HttpContext.RequestAborted))
            {
                continue;
            }

            var group = new SelectListGroup { Name = provider.DisplayName };

            foreach (var option in await provider.ListAsync(HttpContext.RequestAborted))
            {
                var value = provider.Name + "|" + option.Id;

                audiences.Add(new SelectListItem(option.DisplayText, value, string.Equals(value, model.Audience, StringComparison.Ordinal)) { Group = group });
            }
        }

        model.Audiences = audiences;
    }

    // The provider and the id of the audience picked, when it can still be sent to.
    private async Task<(IOutreachAudienceProvider Provider, string Id)> AudienceAsync(string audience)
    {
        var separator = audience?.IndexOf('|') ?? -1;

        if (separator <= 0)
        {
            return (null, null);
        }

        var name = audience[..separator];
        var id = audience[(separator + 1)..];
        var provider = _audienceProviders.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));

        return provider is not null
            && await provider.CanSendAsync(User, HttpContext.RequestAborted)
            && await provider.FindAsync(id, HttpContext.RequestAborted) is { IsAvailable: true }
            ? (provider, id)
            : (null, null);
    }
}
