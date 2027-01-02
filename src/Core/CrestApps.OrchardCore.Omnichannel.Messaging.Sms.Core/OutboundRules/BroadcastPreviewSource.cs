using System.Security.Claims;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.OutboundRules;

/// <summary>
/// Lists who a broadcast of texts goes to, so the outbound rules can say ahead of time who would be refused.
/// </summary>
public sealed class BroadcastPreviewSource : IOutboundPreviewSource
{
    /// <summary>
    /// The key of the broadcasts.
    /// </summary>
    public const string SourceKey = "broadcast";

    private readonly IMessagingBroadcastStore _broadcasts;
    private readonly MessagingBroadcastRuns _runs;
    private readonly IEnumerable<IOutreachAudienceSource> _audiences;
    private readonly IMessagingContactResolver _contacts;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BroadcastPreviewSource"/> class.
    /// </summary>
    /// <param name="broadcasts">The broadcasts.</param>
    /// <param name="runs">Describes what a broadcast sends and to whom.</param>
    /// <param name="audiences">List the recipients.</param>
    /// <param name="contacts">Finds the contact of a number.</param>
    /// <param name="phoneNumbers">Reads phone numbers.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The request a link is made for.</param>
    /// <param name="linkGenerator">The link generator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BroadcastPreviewSource(
        IMessagingBroadcastStore broadcasts,
        MessagingBroadcastRuns runs,
        IEnumerable<IOutreachAudienceSource> audiences,
        IMessagingContactResolver contacts,
        IPhoneNumberService phoneNumbers,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator,
        IStringLocalizer<BroadcastPreviewSource> stringLocalizer)
    {
        _broadcasts = broadcasts;
        _runs = runs;
        _audiences = audiences;
        _contacts = contacts;
        _phoneNumbers = phoneNumbers;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key => SourceKey;

    /// <inheritdoc/>
    public async Task<OutboundPreviewSubject> FindAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
    {
        if (!await _authorizationService.AuthorizeAsync(user, MessagingPermissions.SendGroupMessages) ||
            await _broadcasts.FindByIdAsync(id, cancellationToken) is not { Channel: OmnichannelConstants.Channels.Sms } broadcast)
        {
            return null;
        }

        return new OutboundPreviewSubject(
            broadcast.Name,
            _httpContextAccessor.HttpContext is { } context
                ? _linkGenerator.GetPathByAction(context, "Index", "Broadcasts", new { area = MessagingConstants.Feature.Workspace })
                : null);
    }

    /// <inheritdoc/>
    public async Task<OutboundPreviewPage> GetPageAsync(string id, string cursor, int size, CancellationToken cancellationToken = default)
    {
        if (await _broadcasts.FindByIdAsync(id, cancellationToken) is not { } broadcast)
        {
            return new OutboundPreviewPage { Problem = S["This broadcast was deleted."] };
        }

        if (await _runs.CreateAsync(broadcast, cancellationToken) is not { } run ||
            _audiences.FirstOrDefault(audience => string.Equals(audience.Name, run.AudienceSource, StringComparison.Ordinal)) is not { } audience)
        {
            return new OutboundPreviewPage { Problem = S["The audience of this broadcast can't be sent to any more."] };
        }

        var page = await audience.GetPageAsync(run, cursor, size, cancellationToken);
        var purpose = ReadText(run, MessagingOutreachConstants.ContactPurposeProperty);
        var setBy = ReadText(run, MessagingOutreachConstants.ContactPurposeSetByProperty);
        var sender = ReadNumber(run.SenderAddress);
        var contacts = new List<OutboundPreviewContact>(page.Recipients.Count);

        foreach (var recipient in page.Recipients)
        {
            // The audience leaves these out itself.
            if (!string.IsNullOrEmpty(recipient.SkipReason) || string.IsNullOrWhiteSpace(recipient.Address))
            {
                continue;
            }

            contacts.Add(await CreateAsync(recipient, cancellationToken));
        }

        return new OutboundPreviewPage
        {
            Contacts = contacts,
            NextCursor = page.NextCursor,
        };

        async Task<OutboundPreviewContact> CreateAsync(OutreachRecipient recipient, CancellationToken token)
        {
            var contactId = await _contacts.ResolveContactContentItemIdAsync(OmnichannelConstants.Channels.Sms, recipient.Address, token);

            return new OutboundPreviewContact
            {
                Name = recipient.DisplayName,
                Request = new OutboundContactRequest
                {
                    SourceKey = MessagingOutboundSources.Broadcast,
                    Destination = ReadNumber(recipient.Address),
                    CallerId = sender,
                    Purpose = purpose,
                    PurposeClaimedBy = string.IsNullOrEmpty(purpose) ? null : setBy,
                    Party = string.IsNullOrEmpty(contactId) ? null : new PartyRef(PartyKinds.Contact, contactId),
                },
            };
        }
    }

    private PhoneNumber ReadNumber(string text)
        => PhoneNumber.TryFromE164(PhoneNumberNormalization.ToE164OrTrimmed(text, _phoneNumbers, OutboundRulesConstants.DefaultCountry), out var number)
            ? number
            : default;

    private static string ReadText(OutreachRun run, string name)
        => run.Properties.TryGetValue(name, out var value) ? value?.ToString() : null;
}
