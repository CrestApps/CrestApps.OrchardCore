using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Entities;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;

/// <summary>
/// The service desk's mail on the hosted site: it sets up the business's addresses, posts e-mails to the site's inbound
/// webhooks as a mail provider would, and reads what became of them.
/// </summary>
public sealed class TicketMailbox
{
    /// <summary>
    /// The address whose e-mails become tickets on the first desk.
    /// </summary>
    public const string SupportAddress = "support@w2.example";

    /// <summary>
    /// The address the business's own website sends its forms from. No desk takes its e-mails.
    /// </summary>
    public const string FormAddress = "forms@w2.example";

    /// <summary>
    /// An address like <see cref="SupportAddress"/> that takes one e-mail of a sender and holds the next ones.
    /// </summary>
    public const string LimitedAddress = "limited@w2.example";

    private const string WebhookKey = "w2-webhook-key-5c1d";

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(60);

    private readonly ProfessionalServicesSiteFixture _site;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketMailbox"/> class.
    /// </summary>
    /// <param name="site">The site.</param>
    public TicketMailbox(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the finding of the page checks that is not about these journeys: the Timeline module draws this button one
    /// pixel lower than the smallest target the checks accept. The output of a test still names it.
    /// </summary>
    public static IReadOnlyList<string> TimelineFindings { get; } = ["target-size: button.btn.btn-link \"Redact\""];

    /// <summary>
    /// Makes a <c>Message-ID</c> no other e-mail has.
    /// </summary>
    /// <returns>The id, without angle brackets.</returns>
    public static string NewMessageId()
        => $"w2-{Guid.NewGuid():N}@customer.example";

    /// <summary>
    /// Writes an e-mail as a mail program sends it.
    /// </summary>
    /// <param name="from">The sender's address.</param>
    /// <param name="messageId">Its <c>Message-ID</c>.</param>
    /// <param name="inReplyTo">The <c>Message-ID</c> of the e-mail it answers, or <see langword="null"/>.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="body">The text.</param>
    /// <param name="replyTo">The address a form on the website relays the e-mail for, or <see langword="null"/>.</param>
    /// <param name="to">The recipient.</param>
    /// <param name="references">The <c>Message-ID</c>s of the thread, the oldest first; by default the one it answers.</param>
    /// <returns>The e-mail.</returns>
    public static string Mime(string from, string messageId, string inReplyTo, string subject, string body, string replyTo = null, string to = SupportAddress, IEnumerable<string> references = null)
    {
        var builder = new StringBuilder()
            .Append(FormattableString.Invariant($"From: Casey Customer <{from}>\r\n"))
            .Append(FormattableString.Invariant($"To: {to}\r\n"))
            .Append(FormattableString.Invariant($"Subject: {subject}\r\n"))
            .Append(FormattableString.Invariant($"Message-ID: <{messageId}>\r\n"));

        if (replyTo is not null)
        {
            builder.Append(FormattableString.Invariant($"Reply-To: Vic Visitor <{replyTo}>\r\n"));
        }

        if (inReplyTo is not null)
        {
            builder
                .Append(FormattableString.Invariant($"In-Reply-To: <{inReplyTo}>\r\n"))
                .Append(FormattableString.Invariant($"References: {string.Join(' ', (references ?? [inReplyTo]).Select(id => $"<{id}>"))}\r\n"));
        }

        return builder
            .Append("Date: Mon, 16 Nov 2026 12:00:00 -0500\r\n")
            .Append("MIME-Version: 1.0\r\n")
            .Append("Content-Type: text/plain; charset=utf-8\r\n")
            .Append("\r\n")
            .Append(body)
            .Append("\r\n")
            .ToString();
    }

    /// <summary>
    /// Waits until something the site does is there to see.
    /// </summary>
    /// <typeparam name="T">What is waited for.</typeparam>
    /// <param name="probe">Looks for it; <see langword="null"/> while it is not there.</param>
    /// <returns>It.</returns>
    public static async Task<T> WaitForAsync<T>(Func<Task<T>> probe)
        where T : class
    {
        var until = DateTime.UtcNow.Add(_wait);

        while (DateTime.UtcNow < until)
        {
            if (await probe() is { } value)
            {
                return value;
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("The e-mail was not processed in time.");
    }

    /// <summary>
    /// Answers the ticket a page shows, as an agent does.
    /// </summary>
    /// <param name="page">The ticket's page.</param>
    /// <param name="body">The answer.</param>
    /// <param name="statusId">The status to set, or <see langword="null"/> to keep it.</param>
    /// <returns>A task.</returns>
    public static async Task ReplyAsync(SitePage page, string body, string statusId = null)
    {
        // The page looks up help articles a moment after the agent stops writing. Sending before the answer is there would
        // cancel the request, which the page's checks count as a failed one.
        var articles = await page.Page.RunAndWaitForResponseAsync(
            () => page.Page.Locator("#ticket-reply-body").FillAsync(body),
            response => response.Url.Contains("/help/api/suggest", StringComparison.Ordinal));
        await articles.FinishedAsync();

        if (statusId is not null)
        {
            await page.Page.Locator("#ticket-reply-status").SelectOptionAsync(statusId);
        }

        await page.Page.Locator("form:has(#ticket-reply-body) button[type='submit']").Last.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// Sets up the addresses, the webhook key and the mapping to the first desk. Skips the test when the site is not hosted
    /// by the run.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task SetUpAsync()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The service desk's mail is set up through the host, so its tests run on the hosted site only.");
        }

        await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var protector = services.GetRequiredService<IEmailSecretProtector>();
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();

            site.Put(new EmailInboundSettings { WebhookKey = protector.Protect(WebhookKey) });
            await siteService.UpdateSiteSettingsAsync(site);

            await SetUpAddressAsync(services, FormAddress, takesTickets: false);
            await SetUpAddressAsync(services, SupportAddress, takesTickets: true);
            await SetUpAddressAsync(services, LimitedAddress, takesTickets: true, new EmailInboundThrottleSettings { MaxMessages = 1 });
        });
    }

    /// <summary>
    /// Posts an e-mail as a provider that checks the sender's domain as it receives the e-mail, and says that it passed.
    /// </summary>
    /// <param name="mime">The e-mail.</param>
    /// <param name="domain">The domain that passed.</param>
    /// <returns>The site's answer.</returns>
    public async Task<HttpStatusCode> PostCheckedAsync(string mime, string domain = "customer.example")
    {
        using var http = new HttpClient { BaseAddress = _site.SiteUrl };
        using var content = new MultipartFormDataContent
        {
            { new StringContent(mime), "email" },
            { new StringContent($"{{@{domain} : pass}}"), "dkim" },
        };
        using var response = await http.PostAsync($"api/omnichannel/email/inbound/sendgrid?key={Uri.EscapeDataString(WebhookKey)}", content);

        return response.StatusCode;
    }

    /// <summary>
    /// Posts what a visitor sent with the form of the business's own website. The form's e-mail passes the check of the
    /// business's domain.
    /// </summary>
    /// <param name="typedAddress">The address the visitor typed.</param>
    /// <param name="messageId">The e-mail's <c>Message-ID</c>.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="body">What the visitor wrote.</param>
    /// <param name="to">The recipient.</param>
    /// <returns>A task.</returns>
    public async Task PostFormAsync(string typedAddress, string messageId, string subject, string body, string to = SupportAddress)
        => Assert.Equal(HttpStatusCode.OK, await PostCheckedAsync(Mime(FormAddress, messageId, null, subject, body, replyTo: typedAddress, to: to), "w2.example"));

    /// <summary>
    /// Posts an e-mail to the raw-MIME webhook, as a mail relay does: nothing says that the sender's domain was checked.
    /// </summary>
    /// <param name="mime">The e-mail.</param>
    /// <returns>A task.</returns>
    public async Task PostUncheckedAsync(string mime)
    {
        using var http = new HttpClient { BaseAddress = _site.SiteUrl };
        using var content = new StringContent(mime, Encoding.UTF8, "message/rfc822");
        using var response = await http.PostAsync($"api/omnichannel/email/inbound/mime?key={Uri.EscapeDataString(WebhookKey)}", content);

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Gets the signed reference the ticket's e-mails carry.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <returns>The reference.</returns>
    public Task<string> ReferenceAsync(string ticketId)
        => _site.InSiteAsync(services => Task.FromResult(services.GetRequiredService<TicketEmailReferences>().Create(ticketId)));

    /// <summary>
    /// Finds the ticket whose thread an e-mail is part of.
    /// </summary>
    /// <param name="messageId">The e-mail's <c>Message-ID</c>.</param>
    /// <returns>The ticket's id, or <see langword="null"/>.</returns>
    public Task<string> TicketOfAsync(string messageId)
        => _site.InSiteAsync(async services =>
        {
            var message = await services.GetRequiredService<ITicketEmailThreads>().FindMessagesAsync([messageId], TestContext.Current.CancellationToken).FirstOrDefaultAsync(TestContext.Current.CancellationToken);

            return message?.TicketId;
        });

    /// <summary>
    /// Gets a ticket when it is in a status of a category.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="category">The category.</param>
    /// <returns>The ticket, or <see langword="null"/> when its status is another.</returns>
    public Task<ContentItem> TicketInAsync(string ticketId, TicketStatusCategory category)
        => _site.InSiteAsync(async services =>
        {
            var ticket = await services.GetRequiredService<ITicketService>().GetAsync(ticketId);

            return ticket?.GetOrCreate<TicketPart>().StatusCategory == category ? ticket : null;
        });

    /// <summary>
    /// Counts the site's tickets, to tell whether an e-mail opened one.
    /// </summary>
    /// <returns>How many there are.</returns>
    public Task<int> CountTicketsAsync()
        => _site.InSiteAsync(services => services.GetRequiredService<ISession>()
            .QueryIndex<ContentItemIndex>(index => index.ContentType == TicketsConstants.DefaultContentType && index.Latest)
            .CountAsync(TestContext.Current.CancellationToken));

    /// <summary>
    /// Finds the entries of a ticket's conversation that contain a text.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="text">The text.</param>
    /// <returns>The entries.</returns>
    public Task<IReadOnlyList<TimelineEntry>> EntriesAsync(string ticketId, string text)
        => _site.InSiteAsync<IReadOnlyList<TimelineEntry>>(async services =>
        {
            var page = await services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery { Subject = new RecordRef(TicketsConstants.RecordKind, ticketId), IncludeInternal = true }, TestContext.Current.CancellationToken);

            return [.. page.Entries.Where(entry => entry.Body?.Contains(text, StringComparison.Ordinal) == true)];
        });

    /// <summary>
    /// Finds an entry of a ticket's conversation by a text.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="text">The text.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public async Task<TimelineEntry> EntryAsync(string ticketId, string text)
    {
        var entries = await EntriesAsync(ticketId, text);

        return entries.Count > 0 ? entries[0] : null;
    }

    private static async Task SetUpAddressAsync(IServiceProvider services, string value, bool takesTickets, EmailInboundThrottleSettings throttle = null)
    {
        var endpoints = services.GetRequiredService<IOmnichannelChannelEndpointManager>();
        var address = await endpoints.GetByServiceAddressAsync(OmnichannelConstants.Channels.Email, value);

        if (address is null)
        {
            address = await endpoints.NewAsync();
            address.AddressType = OmnichannelAddressTypes.EmailAddress;
            address.Value = value;
            address.Capabilities = [OmnichannelConstants.Channels.Email];
            address.Put(new EmailAddressSettings { SenderName = "W2 Support", InboundMode = EmailInboundMode.Webhook, InboundThrottle = throttle ?? new EmailInboundThrottleSettings() });
            await endpoints.CreateAsync(address);
        }

        if (!takesTickets)
        {
            return;
        }

        var mappings = services.GetRequiredService<ICatalogManager<TicketEmailAddress>>();

        if ((await mappings.GetAllAsync()).All(mapping => mapping.AddressId != address.ItemId))
        {
            var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).OrderBy(item => item.Name, StringComparer.Ordinal).First();
            var mapping = await mappings.NewAsync();

            mapping.Name = "W2 " + value.Split('@')[0];
            mapping.AddressId = address.ItemId;
            mapping.DeskId = desk.ItemId;
            mapping.Enabled = true;
            await mappings.CreateAsync(mapping);
        }
    }
}
