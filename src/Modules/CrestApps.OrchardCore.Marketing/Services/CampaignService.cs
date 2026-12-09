using System.Text.Encodings.Web;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Outreach;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketing.Services;

/// <summary>
/// Sends campaigns through the outreach engine: each one to its segment's customers who accept marketing and have an
/// email, or to its mailing list's subscribed members, in batches, picking up where the last batch stopped, with an
/// unsubscribe link to the site's e-mail preferences page. Every e-mail leaves from one of the business's e-mail addresses
/// of the Email Messaging Channel, as a messaging broadcast does, so the address's sending limits, warm-up, suppression
/// list and one-click unsubscribe headers apply.
/// </summary>
public sealed class CampaignService
{
    // The purpose of the links campaigns carried before the e-mail preferences page; only read now, so e-mails already
    // sent keep working until their links expire.
    private const string UnsubscribePurpose = "CrestApps.Marketing.Unsubscribe";

    // The made-up recipient of the editor's preview.
    internal const string SampleFirstName = "Alex";
    internal const string SampleLastName = "Sample";
    internal const string SampleEmail = "alex.sample@example.com";

    /// <summary>
    /// The value of the editor's <c>PreviewAs</c> choice that previews the e-mail for a recipient who gave no name.
    /// </summary>
    public const string PreviewAsNoName = "NoName";

    // The preview's unsubscribe link goes nowhere: a signed link per keystroke is waste, and it needs no base URL.
    private const string PreviewUnsubscribeUrl = "#unsubscribe";

    private readonly ICampaignStore _campaigns;
    private readonly ISegmentStore _segments;
    private readonly ICustomerPurchasesStore _purchases;
    private readonly ICustomerStore _customers;
    private readonly ILiquidTemplateManager _liquid;
    private readonly ISiteService _siteService;
    private readonly IOmnichannelChannelEndpointManager _endpointManager;
    private readonly IMessagingConversationService _conversationService;
    private readonly IOutreachEngine _outreachEngine;
    private readonly CampaignProgressReader _progressReader;
    private readonly SignedTokenService _signedTokenService;
    private readonly IUnsubscribeLinks _unsubscribeLinks;
    private readonly IEnumerable<IBulkSendCheck> _bulkSendChecks;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public CampaignService(
        ICampaignStore campaigns,
        ISegmentStore segments,
        ICustomerPurchasesStore purchases,
        ICustomerStore customers,
        ILiquidTemplateManager liquid,
        ISiteService siteService,
        SignedTokenService signedTokenService,
        IUnsubscribeLinks unsubscribeLinks,
        IClock clock,
        IStringLocalizer<CampaignService> stringLocalizer,
        IOmnichannelChannelEndpointManager endpointManager,
        IMessagingConversationService conversationService,
        IOutreachEngine outreachEngine,
        CampaignProgressReader progressReader,
        IEnumerable<IBulkSendCheck> bulkSendChecks,
        ILogger<CampaignService> logger)
    {
        _campaigns = campaigns;
        _segments = segments;
        _purchases = purchases;
        _customers = customers;
        _liquid = liquid;
        _siteService = siteService;
        _endpointManager = endpointManager;
        _conversationService = conversationService;
        _outreachEngine = outreachEngine;
        _progressReader = progressReader;
        _signedTokenService = signedTokenService;
        _unsubscribeLinks = unsubscribeLinks;
        _bulkSendChecks = bulkSendChecks ?? [];
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Gets whether the business has an e-mail address a campaign can be sent from.
    /// </summary>
    public async Task<bool> CanSendAsync()
        => (await ListSenderAddressesAsync()).Count > 0;

    /// <summary>
    /// Returns the business's e-mail addresses a campaign can be sent from: the addresses of the Email Messaging Channel,
    /// by name.
    /// </summary>
    public async Task<IReadOnlyList<OmnichannelChannelEndpoint>> ListSenderAddressesAsync()
        => (await _endpointManager.GetAllAsync())
            .Where(endpoint => endpoint.HasCapability(OmnichannelConstants.Channels.Email) && !string.IsNullOrWhiteSpace(endpoint.Value))
            .OrderBy(endpoint => endpoint.DisplayText ?? endpoint.Value, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>
    /// Returns the e-mail address a campaign can be sent from with the given value, or <see langword="null"/> when the
    /// business has no such address, such as one deleted since the campaign was saved.
    /// </summary>
    /// <param name="address">The address, as the campaign keeps it.</param>
    public async Task<OmnichannelChannelEndpoint> FindSenderAddressAsync(string address)
        => string.IsNullOrWhiteSpace(address)
            ? null
            : (await ListSenderAddressesAsync()).FirstOrDefault(endpoint => string.Equals(endpoint.Value.Trim(), address.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Returns why an e-mail address can't send a campaign the way mailbox providers require of bulk mail, such as without
    /// the one-click unsubscribe headers, or <see langword="null"/> when it can, or when there is no address to check.
    /// Sending a campaign is refused for that reason, and its editor warns.
    /// </summary>
    /// <param name="senderAddress">The address the campaign is sent from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<string> BulkSendProblemAsync(string senderAddress, CancellationToken cancellationToken = default)
        => _bulkSendChecks.FindProblemAsync(OmnichannelConstants.Channels.Email, senderAddress, cancellationToken);

    /// <summary>
    /// Returns the unsubscribe link a campaign e-mail to an address carries: the site's e-mail preferences page, for all
    /// marketing e-mail. Returns <see langword="null"/> when the address is empty or the site has no base URL.
    /// </summary>
    /// <param name="email">The address the e-mail goes to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<string> CreateUnsubscribeUrlAsync(string email, CancellationToken cancellationToken = default)
        => _unsubscribeLinks.CreateUrlAsync(email, UnsubscribeScope.AllMarketing, cancellationToken);

    /// <summary>
    /// Returns the unsubscribe link an e-mail of a campaign to an address carries: the site's e-mail preferences page,
    /// for the campaign's mailing list when it goes to one, and for all marketing e-mail when it goes to a segment.
    /// Returns <see langword="null"/> when the address is empty or the site has no base URL.
    /// </summary>
    /// <param name="campaign">The campaign.</param>
    /// <param name="email">The address the e-mail goes to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<string> CreateUnsubscribeUrlAsync(Campaign campaign, string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        return _unsubscribeLinks.CreateUrlAsync(email, GetUnsubscribeScope(campaign), cancellationToken);
    }

    /// <summary>
    /// Returns what the unsubscribe links of a campaign stop: the campaign's mailing list when it goes to one, and all
    /// marketing e-mail when it goes to a segment.
    /// </summary>
    /// <param name="campaign">The campaign.</param>
    public static UnsubscribeScope GetUnsubscribeScope(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        return CampaignAudienceKinds.IsMailingList(campaign.AudienceKind)
            ? new UnsubscribeScope { Kind = MailingListsConstants.UnsubscribeScopeKind, Id = campaign.MailingListId }
            : UnsubscribeScope.AllMarketing;
    }

    /// <summary>
    /// Returns the customer the token of an unsubscribe link sent before the e-mail preferences page is for, or
    /// <see langword="null"/> when it isn't valid any more.
    /// </summary>
    public string ReadUnsubscribeToken(string token)
        => _signedTokenService.Unprotect(UnsubscribePurpose, token);

    /// <summary>
    /// Returns a campaign's subject and HTML body for a customer.
    /// </summary>
    public Task<(string Subject, string Html)> RenderAsync(Campaign campaign, Customer customer, CustomerPurchases purchases, string unsubscribeUrl)
        => RenderAsync(campaign, new CampaignCustomer(customer, purchases), new CampaignRecipient(customer?.GetName(), customer?.Email), unsubscribeUrl);

    /// <summary>
    /// Returns a campaign's subject and HTML body for one recipient, with the unsubscribe link added at the end when the
    /// body has none. A member of a mailing list is not a customer: its <c>Customer</c> values carry only the member's
    /// name and address.
    /// </summary>
    /// <param name="campaign">The campaign.</param>
    /// <param name="customer">What the Liquid knows as <c>Customer</c>.</param>
    /// <param name="recipient">What the Liquid knows as <c>Recipient</c>: the name and address the e-mail goes to.</param>
    /// <param name="unsubscribeUrl">The recipient's unsubscribe link.</param>
    public async Task<(string Subject, string Html)> RenderAsync(Campaign campaign, CampaignCustomer customer, CampaignRecipient recipient, string unsubscribeUrl)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        var site = await _siteService.GetSiteSettingsAsync();
        var values = new Dictionary<string, FluidValue>
        {
            ["Customer"] = ObjectValue.Create(customer ?? CampaignCustomer.ForRecipient(null, null)),
            ["Recipient"] = ObjectValue.Create(recipient ?? new CampaignRecipient(null, null)),
            ["UnsubscribeUrl"] = StringValue.Create(unsubscribeUrl ?? string.Empty),
            ["StoreName"] = StringValue.Create(site.SiteName ?? string.Empty),
        };

        // Orchard Core's Liquid renders an empty template as null, as the editor's preview has before a subject is written.
        var subject = await _liquid.RenderStringAsync(campaign.Subject ?? string.Empty, NullEncoder.Default, values) ?? string.Empty;
        var html = await _liquid.RenderStringAsync(campaign.Body ?? string.Empty, HtmlEncoder.Default, values) ?? string.Empty;

        // Every campaign carries its unsubscribe link, whether or not the body does.
        if (!string.IsNullOrEmpty(unsubscribeUrl) && !html.Contains(unsubscribeUrl, StringComparison.Ordinal))
        {
            html += $"<p style=\"font-size:12px;color:#6c757d\"><a href=\"{HtmlEncoder.Default.Encode(unsubscribeUrl)}\">{HtmlEncoder.Default.Encode(S["Unsubscribe from these emails"])}</a></p>";
        }

        return (subject.Trim(), html);
    }

    /// <summary>
    /// Returns a campaign's subject and HTML body as a made-up recipient would get them, for the editor's preview: a
    /// customer with a few orders for a campaign to a segment, or a member of a mailing list, who is not a customer. It
    /// renders as the e-mails do, the unsubscribe link added at the end when the body has none.
    /// </summary>
    /// <param name="campaign">The campaign, with the subject and body being written.</param>
    /// <param name="withoutName">
    /// Whether the made-up recipient gave no name, as a member of a mailing list or a guest customer may not have, so a
    /// greeting written around a name can be checked before the campaign is sent.
    /// </param>
    public Task<(string Subject, string Html)> RenderPreviewAsync(Campaign campaign, bool withoutName = false)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        var name = withoutName ? null : $"{SampleFirstName} {SampleLastName}";

        return CampaignAudienceKinds.IsMailingList(campaign.AudienceKind)
            ? RenderAsync(campaign, CampaignCustomer.ForRecipient(name, SampleEmail), new CampaignRecipient(name, SampleEmail), PreviewUnsubscribeUrl)
            : RenderAsync(campaign, CampaignCustomer.Sample(_clock.UtcNow, withoutName), new CampaignRecipient(name, SampleEmail), PreviewUnsubscribeUrl);
    }

    /// <summary>
    /// Renders a subject and body being written as a made-up recipient would get them, for the editor's live preview and
    /// the <c>previewMarketingCampaign</c> AI tool: Alex Sample, or someone who gave no name. Liquid that can't be parsed
    /// or rendered comes back as errors, not as an exception.
    /// </summary>
    /// <param name="subject">The subject, with Liquid.</param>
    /// <param name="body">The HTML body, with Liquid.</param>
    /// <param name="audienceKind">Who the campaign goes to: a segment's customers or a mailing list's members.</param>
    /// <param name="withoutName">Whether the made-up recipient gave no name.</param>
    /// <returns>The rendered subject and HTML, or the Liquid errors.</returns>
    public async Task<CampaignPreview> PreviewAsync(string subject, string body, string audienceKind, bool withoutName = false)
    {
        var errors = new List<string>();

        if (!string.IsNullOrEmpty(subject) && !_liquid.Validate(subject, out var subjectErrors))
        {
            errors.AddRange(subjectErrors.Select(error => S["Subject: {0}", error].Value));
        }

        if (!string.IsNullOrEmpty(body) && !_liquid.Validate(body, out var bodyErrors))
        {
            errors.AddRange(bodyErrors);
        }

        if (errors.Count > 0)
        {
            return CampaignPreview.Failed(errors);
        }

        var campaign = new Campaign
        {
            AudienceKind = CampaignAudienceKinds.IsMailingList(audienceKind) ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment,
            Subject = subject,
            Body = body,
        };

        try
        {
            var (renderedSubject, html) = await RenderPreviewAsync(campaign, withoutName);

            return CampaignPreview.Rendered(renderedSubject, html);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or FormatException or ParseException)
        {
            return CampaignPreview.Failed([exception.Message]);
        }
    }

    /// <summary>
    /// Sends a campaign to one address, from the campaign's e-mail address and the way its e-mails go out, as the first
    /// customer of its segment would get it, or, for a campaign to a mailing list, as a member with that address would.
    /// The test's unsubscribe link is for the test address, so following it never unsubscribes the sample customer. A
    /// test the address's sending limits hold back goes out when the address has room.
    /// </summary>
    public async Task<CampaignTestResult> SendTestAsync(Campaign campaign, string to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        if (string.IsNullOrWhiteSpace(to))
        {
            return CampaignTestResult.Failed(S["Enter the address to send the test to."]);
        }

        if (await FindSenderAddressAsync(campaign.SenderAddress) is null)
        {
            return CampaignTestResult.Failed(S["Choose the e-mail address the campaign is sent from."]);
        }

        var unsubscribeUrl = await CreateUnsubscribeUrlAsync(campaign, to, cancellationToken);

        if (string.IsNullOrEmpty(unsubscribeUrl))
        {
            return CampaignTestResult.Failed(S["Campaign e-mails need the site's base URL for their unsubscribe link."]);
        }

        string subject;
        string html;

        if (CampaignAudienceKinds.IsMailingList(campaign.AudienceKind))
        {
            (subject, html) = await RenderAsync(campaign, CampaignCustomer.ForRecipient(null, to.Trim()), new CampaignRecipient(null, to.Trim()), unsubscribeUrl);
        }
        else
        {
            var sample = await FindSampleAsync(campaign, cancellationToken);

            (subject, html) = await RenderAsync(campaign, sample.Customer, sample.Purchases, unsubscribeUrl);
        }

        var result = await _conversationService.SendDirectAsync(new MessagingDirectSendRequest
        {
            Channel = OmnichannelConstants.Channels.Email,
            ServiceAddress = campaign.SenderAddress,
            ContactAddress = to.Trim(),
            Subject = "[Test] " + subject,
            Body = EmailHtmlToText.Convert(html),
            HtmlBody = html,
            UnsubscribeUrl = unsubscribeUrl,
            Purpose = MessagingOutboundPurpose.Broadcast,
        }, cancellationToken);

        if (result.Succeeded)
        {
            return CampaignTestResult.Sent();
        }

        // Held back by the address's sending limits, or waiting for a retry: the outbox sends it later.
        return string.Equals(result.Message?.DeliveryStatus, MessageDeliveryStatus.Queued.ToString(), StringComparison.Ordinal)
            ? CampaignTestResult.Queued()
            : CampaignTestResult.Failed(result.Error);
    }

    /// <summary>
    /// Starts a scheduled campaign whose time has come, and hands a sending campaign to the outreach engine, which sends
    /// it to its segment, or to its mailing list's subscribed members, in batches. A campaign that was half sent before
    /// it carries its counts and position over. Returns whether a run was started.
    /// </summary>
    /// <remarks>
    /// A run to a mailing list reads the list through the mailing lists Outreach audience; while the Mailing Lists
    /// feature is off, the engine keeps the run waiting rather than failing it.
    /// </remarks>
    public async Task<bool> StartSendingAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        var now = _clock.UtcNow;

        if (campaign.Status == CampaignStatus.Scheduled && campaign.ScheduledUtc <= now)
        {
            campaign.Status = CampaignStatus.Sending;
            campaign.StartedUtc = now;
        }

        if (campaign.Status != CampaignStatus.Sending || !string.IsNullOrEmpty(campaign.OutreachRunId))
        {
            return false;
        }

        // Checked again as the campaign starts, not only when it was sent or scheduled: the sending address may have moved
        // since to a transport that can't add the one-click unsubscribe headers mailbox providers require of bulk mail.
        // The campaign goes back to a draft, where its editor says why.
        if (await BulkSendProblemAsync(campaign.SenderAddress, cancellationToken) is { } problem)
        {
            campaign.Status = CampaignStatus.Draft;
            campaign.StartedUtc = null;
            campaign.ModifiedUtc = now;
            await _campaigns.UpdateAsync(campaign, cancellationToken);

            _logger.LogWarning("Campaign {CampaignId} went back to a draft instead of sending: {Problem}", campaign.ItemId.SanitizeLogValue(), problem.SanitizeLogValue());

            return false;
        }

        var run = await _outreachEngine.StartAsync(BuildRun(campaign), cancellationToken);

        campaign.OutreachRunId = run.ItemId;
        campaign.ModifiedUtc = now;
        await _campaigns.UpdateAsync(campaign, cancellationToken);

        return true;
    }

    /// <summary>
    /// Sends a campaign, as its page's Send does: when the campaign's e-mail address to send from is gone or the site has no
    /// base URL (which the unsubscribe link needs) nothing changes; a campaign whose send time is still to come is
    /// scheduled; otherwise it is marked as sending, and the Marketing background task starts its outreach run, which skips
    /// opted-out addresses.
    /// </summary>
    /// <param name="campaign">The campaign, a draft or a scheduled one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the campaign was scheduled, queued for sending, or left as it was.</returns>
    public async Task<CampaignSendStart> QueueSendAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        if (string.IsNullOrWhiteSpace((await _siteService.GetSiteSettingsAsync()).BaseUrl) || await FindSenderAddressAsync(campaign.SenderAddress) is null)
        {
            return CampaignSendStart.NotConfigured;
        }

        var now = _clock.UtcNow;

        if (campaign.ScheduledUtc is { } scheduled && scheduled > now)
        {
            campaign.Status = CampaignStatus.Scheduled;
            await _campaigns.UpdateAsync(campaign, cancellationToken);

            return CampaignSendStart.Scheduled;
        }

        campaign.Status = CampaignStatus.Sending;
        campaign.StartedUtc = now;
        await _campaigns.UpdateAsync(campaign, cancellationToken);

        return CampaignSendStart.Sending;
    }

    /// <summary>
    /// Cancels a scheduled or sending campaign, and stops its outreach run so nothing more goes out. A sent campaign whose
    /// sending address held some of its e-mails back can be canceled too: the e-mails still waiting are then not sent.
    /// </summary>
    public async Task<bool> CancelAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        // The campaign's Queued count keeps every e-mail ever held back; the outbox's outcomes tell which still wait.
        if (campaign.Status is not (CampaignStatus.Scheduled or CampaignStatus.Sending)
            && !(campaign.Status == CampaignStatus.Sent && (await _progressReader.GetAsync(campaign)).Queued > 0))
        {
            return false;
        }

        campaign.Status = CampaignStatus.Canceled;
        campaign.ModifiedUtc = _clock.UtcNow;
        await _campaigns.UpdateAsync(campaign, cancellationToken);
        await _outreachEngine.CancelAsync(campaign.OutreachRunId, cancellationToken);

        return true;
    }

    /// <summary>
    /// Returns how many of a segment's customers a campaign would go to now: those who accept marketing and have an email.
    /// </summary>
    public async Task<(int InSegment, int Reachable)> CountAsync(Segment segment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(segment);

        var now = _clock.UtcNow;
        var total = await _purchases.CountAsync(segment.Rules, now, cancellationToken);
        var reachable = 0;
        string cursor = null;

        // Reading every customer is fine for a store's segment sizes; a preview stops counting at 10,000.
        for (var read = 0; read < 10_000;)
        {
            var batch = await _purchases.ListAsync(segment.Rules, now, cursor, 500, cancellationToken);

            foreach (var purchases in batch)
            {
                if (await _customers.FindByIdAsync(purchases.ItemId, cancellationToken) is { AcceptsMarketing: true, Status: CustomerStatus.Active, Email.Length: > 0 })
                {
                    reachable++;
                }
            }

            read += batch.Count;

            if (batch.Count < 500)
            {
                break;
            }

            cursor = batch[^1].Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return (total, reachable);
    }

    /// <summary>
    /// Returns the outreach run that sends a campaign: to its segment's customers, or to its mailing list's subscribed
    /// members, by e-mail from the campaign's address through the Email Messaging Channel, as a messaging broadcast is
    /// sent, checking before each e-mail that the recipient has not stopped marketing. The run carries the campaign's
    /// counts and position over.
    /// </summary>
    /// <param name="campaign">The campaign.</param>
    internal static OutreachRun BuildRun(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        var toList = CampaignAudienceKinds.IsMailingList(campaign.AudienceKind);
        var run = new OutreachRun
        {
            Name = campaign.Name,
            OwnerType = MarketingOutreachConstants.CampaignOwnerType,
            OwnerId = campaign.ItemId,
            AudienceSource = toList
                ? MailingListsConstants.OutreachAudienceSource
                : MarketingOutreachConstants.SegmentAudienceSource,

            // Sent as bulk mail on the Email Messaging Channel, so the address's sending limits, warm-up, suppression list
            // and one-click unsubscribe headers apply, and a held-back e-mail waits in the messaging outbox for its turn.
            Sender = MessagingOutreachConstants.Sender,
            Channel = OmnichannelConstants.Channels.Email,
            SenderAddress = campaign.SenderAddress,

            // Before each e-mail the engine asks the consent service whether the recipient still accepts marketing, so
            // an unsubscribe recorded after the audience page was read still stops the e-mail. A member of a list is
            // checked by address; a customer by the customer record too.
            ConsentChannel = ConsentChannels.Email,
            ConsentContactKind = toList ? null : ConsentContactKinds.Customer,
            ConsentPurpose = ConsentPurposes.Marketing,
            Renderer = MarketingOutreachConstants.CampaignRenderer,
            PageSize = MarketingOutreachConstants.PageSize,
            Template = new OutreachTemplate { Subject = campaign.Subject, Body = campaign.Body, IsHtml = true },
            Cursor = campaign.Cursor,
            Sent = campaign.Sent,
            Queued = campaign.Queued,
            Skipped = campaign.Skipped,
            Failed = campaign.Failed,
        };

        if (toList)
        {
            // The mailing lists audience reads the list from the run, and the run stays owned by the campaign, so its
            // progress is still copied back onto it.
            run.Properties[MailingListsConstants.OutreachListIdProperty] = campaign.MailingListId;
        }

        return run;
    }

    private async Task<(Customer Customer, CustomerPurchases Purchases)> FindSampleAsync(Campaign campaign, CancellationToken cancellationToken)
    {
        if (await _segments.FindByIdAsync(campaign.SegmentId, cancellationToken) is { } segment &&
            await _purchases.ListAsync(segment.Rules, _clock.UtcNow, null, 1, cancellationToken) is [var purchases, ..])
        {
            return (await _customers.FindByIdAsync(purchases.ItemId, cancellationToken), purchases);
        }

        return (null, null);
    }
}

/// <summary>
/// A campaign's subject and body as a made-up recipient would get them, or the Liquid errors that kept them from
/// rendering.
/// </summary>
public sealed class CampaignPreview
{
    private CampaignPreview(string subject, string html, IReadOnlyList<string> errors)
    {
        Subject = subject;
        Html = html;
        Errors = errors;
    }

    /// <summary>
    /// Gets the rendered subject.
    /// </summary>
    public string Subject { get; }

    /// <summary>
    /// Gets the rendered HTML body, with the unsubscribe link.
    /// </summary>
    public string Html { get; }

    /// <summary>
    /// Gets the Liquid errors, empty when it rendered.
    /// </summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>
    /// Gets whether the subject and body rendered.
    /// </summary>
    public bool Succeeded
        => Errors.Count == 0;

    internal static CampaignPreview Rendered(string subject, string html)
        => new(subject, html, []);

    internal static CampaignPreview Failed(IReadOnlyList<string> errors)
        => new(null, null, errors);
}

/// <summary>
/// What sending a campaign did.
/// </summary>
public enum CampaignSendStart
{
    /// <summary>
    /// Nothing changed: the campaign's e-mail address to send from is gone, or the site has no base URL.
    /// </summary>
    NotConfigured,

    /// <summary>
    /// The campaign starts sending at its send time.
    /// </summary>
    Scheduled,

    /// <summary>
    /// The campaign is marked as sending; the background task starts its outreach run.
    /// </summary>
    Sending,
}

/// <summary>
/// What a campaign's Liquid knows about the customer it's for. For a member of a mailing list, who is not a customer, it
/// holds the member's name and address only.
/// </summary>
public sealed class CampaignCustomer
{
    public CampaignCustomer(Customer customer, CustomerPurchases purchases)
    {
        FirstName = customer?.FirstName ?? customer?.GetName() ?? string.Empty;
        LastName = customer?.LastName ?? string.Empty;
        Name = customer?.GetName() ?? string.Empty;
        Email = customer?.Email ?? string.Empty;
        OrderCount = purchases?.OrderCount ?? 0;
        TotalSpent = purchases?.TotalSpent ?? 0m;
        LastOrderUtc = purchases?.LastOrderUtc;
    }

    private CampaignCustomer(string name, string email)
    {
        FirstName = name ?? string.Empty;
        LastName = string.Empty;
        Name = name ?? string.Empty;
        Email = email ?? string.Empty;
    }

    private CampaignCustomer(string firstName, string lastName, string email, int orderCount, decimal totalSpent, DateTime? lastOrderUtc)
    {
        FirstName = firstName;
        LastName = lastName;
        Name = $"{firstName} {lastName}".Trim();
        Email = email;
        OrderCount = orderCount;
        TotalSpent = totalSpent;
        LastOrderUtc = lastOrderUtc;
    }

    /// <summary>
    /// Returns made-up <c>Customer</c> values for the editor's preview, so no real person's details show while a campaign
    /// is written.
    /// </summary>
    /// <param name="utcNow">The current time, from which the sample's last order is dated.</param>
    /// <param name="withoutName">Whether the sample has no name, as a customer who checked out as a guest may not.</param>
    public static CampaignCustomer Sample(DateTime utcNow, bool withoutName = false)
        => withoutName
            ? new(string.Empty, string.Empty, CampaignService.SampleEmail, 3, 129.95m, utcNow.AddDays(-45))
            : new(CampaignService.SampleFirstName, CampaignService.SampleLastName, CampaignService.SampleEmail, 3, 129.95m, utcNow.AddDays(-45));

    /// <summary>
    /// Returns the <c>Customer</c> values of a recipient who is not a customer, such as a member of a mailing list: the
    /// name (as the first name too, since it isn't split) and the address, with no orders.
    /// </summary>
    /// <param name="name">The recipient's name, or <see langword="null"/>.</param>
    /// <param name="email">The recipient's address.</param>
    public static CampaignCustomer ForRecipient(string name, string email)
        => new(name, email);

    public string FirstName { get; }

    public string LastName { get; }

    public string Name { get; }

    public string Email { get; }

    public int OrderCount { get; }

    public decimal TotalSpent { get; }

    public DateTime? LastOrderUtc { get; }
}

/// <summary>
/// What a campaign's Liquid knows as <c>Recipient</c>: the name and address the e-mail goes to, the same for a customer
/// of a segment and a member of a mailing list.
/// </summary>
public sealed class CampaignRecipient
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CampaignRecipient"/> class.
    /// </summary>
    /// <param name="name">The recipient's name, or <see langword="null"/>.</param>
    /// <param name="email">The address the e-mail goes to.</param>
    public CampaignRecipient(string name, string email)
    {
        Name = name ?? string.Empty;
        Email = email ?? string.Empty;
    }

    /// <summary>
    /// Gets the recipient's name, or an empty text when it isn't known.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the address the e-mail goes to.
    /// </summary>
    public string Email { get; }
}
