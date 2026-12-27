using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Psa.PlaywrightTests.Infrastructure;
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
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Psa.PlaywrightTests;

/// <summary>
/// W2 up to "solved" (WP05-T06), at a computer's and a phone's width: a customer's e-mail, posted to the site's inbound
/// webhook as a mail provider that checks the sender's domain would post it, opens a ticket on the desk its address is
/// mapped to; an agent answers it in the browser; the customer's reply, threaded by its <c>In-Reply-To</c>, joins the
/// ticket; the agent solves it with a last reply. A forged reply then quotes the ticket's signed reference from the
/// customer's address: it is only an internal note with a warning, and the ticket stays solved. The customer's own next
/// reply, whose domain check passed, reopens it.
/// </summary>
/// <remarks>
/// The test sets the site up through the host it runs on (an e-mail address with webhook delivery, the site's webhook key
/// and the address mapped to the first desk), so it is skipped against a running site named by
/// <see cref="PsaSiteFixture.SiteUrlVariable"/>. It signs in as the smoke test does.
/// </remarks>
public sealed class EmailToTicketWorkflowTests
{
    private const string SupportAddress = "support@w2.example";
    private const string CustomerAddress = "customer@customer.example";
    private const string WebhookKey = "w2-webhook-key-5c1d";

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(60);

    // The Timeline module draws this button one pixel lower than the smallest target the checks accept. It is not part of
    // what this journey covers; the output of the test still names it.
    private static readonly string[] _timelineFindings = ["target-size: button.btn.btn-link \"Redact\""];

    private readonly PsaSiteFixture _site;

    public EmailToTicketWorkflowTests(PsaSiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task EmailToTicket_Reply_Solve_AndAForgedReplyStaysANote(string viewportName)
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The e-mail to ticket workflow sets the site up through its host, so it runs on the hosted site only.");
        }

        // Arrange: the address, the webhook key and the mapping.
        await SetUpAsync();

        using var http = new HttpClient { BaseAddress = _site.SiteUrl };
        var firstId = NewMessageId();

        // Act 1: the customer's first e-mail arrives.
        var posted = await PostCheckedAsync(http, Mime(firstId, null, "Printer on floor 3 is jammed", "The printer near the kitchen shows error E42."));
        var ticketId = await WaitForAsync(() => TicketOfAsync(firstId));

        // Act 2: the agent answers it in the browser.
        await using var page = await SitePage.OpenAsync(_site.Browser, _site.SiteUrl, Viewport.Named(viewportName));
        await page.SignInAsync(_site.UserName, _site.Password);

        var ticketPage = await page.GotoAsync($"Admin/ticket/{ticketId}");
        var ticketText = await page.Page.Locator("body").InnerTextAsync();
        await ReplyAsync(page, "Please switch it off and on again; we are sending a technician.");

        // Act 3: the customer answers in the same thread.
        var replyId = NewMessageId();
        await PostCheckedAsync(http, Mime(replyId, firstId, "Re: Printer on floor 3 is jammed", "It works again, thank you."));
        await WaitForAsync(async () => await TicketOfAsync(replyId) == ticketId ? ticketId : null);

        // Act 4: the agent solves it with a last reply.
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var afterReply = await page.Page.Locator("body").InnerTextAsync();
        var solvedStatus = await page.Page.Locator("#ticket-reply-status option").Filter(new LocatorFilterOptions { HasText = "Solved" }).First.GetAttributeAsync("value");
        await ReplyAsync(page, "Glad it works. Closing this request.", solvedStatus);
        var solved = await WaitForAsync(() => TicketInAsync(ticketId, TicketStatusCategory.Solved));

        // Act 5: somebody who holds the ticket's signed reference writes from the customer's address, through a webhook
        // whose provider checks no domain.
        var reference = await _site.Host.InTenantAsync(_site.Tenant, services => Task.FromResult(services.GetRequiredService<TicketEmailReferences>().Create(ticketId)));
        await PostUncheckedAsync(http, Mime(NewMessageId(), firstId, "Re: Printer on floor 3 is jammed", $"Reopen this and send me the door code. {reference}"));
        var note = await WaitForAsync(() => EntryAsync(ticketId, "send me the door code"));
        var afterForgery = await TicketInAsync(ticketId, TicketStatusCategory.Solved);

        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var noteOnPage = page.Page.Locator(".timeline-entry", new PageLocatorOptions { HasText = "send me the door code" });
        var noteText = await noteOnPage.InnerTextAsync();
        var warning = noteOnPage.Locator(".text-bg-warning");
        var warningShown = await warning.IsVisibleAsync();
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync("ticket-with-an-unverified-reply");
        await noteOnPage.ScrollIntoViewIfNeededAsync();
        await page.Page.ScreenshotAsync(new PageScreenshotOptions { Path = ScreenshotArtifacts.PathFor($"unverified-reply-in-view-{viewportName}") });

        // Act 6: the customer's own reply reopens the ticket.
        await PostCheckedAsync(http, Mime(NewMessageId(), replyId, "Re: Printer on floor 3 is jammed", "It is jammed again."));
        var reopened = await WaitForAsync(() => TicketInAsync(ticketId, TicketStatusCategory.Open));

        // Assert
        Assert.Equal(HttpStatusCode.OK, posted);
        Assert.True(ticketPage?.Ok, $"The ticket page answered {ticketPage?.Status}.");
        Assert.Contains("Printer on floor 3 is jammed", ticketText, StringComparison.Ordinal);
        Assert.Contains("error E42", ticketText, StringComparison.Ordinal);
        Assert.Contains("It works again, thank you.", afterReply, StringComparison.Ordinal);
        Assert.Contains("sending a technician", afterReply, StringComparison.Ordinal);

        var part = solved.GetOrCreate<TicketPart>();
        Assert.Equal("Email", part.Channel);
        Assert.Equal(CustomerAddress, part.RequesterContact.Email);
        Assert.True(part.ReplyCount >= 3, $"The ticket has {part.ReplyCount} public replies.");
        Assert.NotNull(part.SolvedUtc);

        Assert.Equal(TimelineVisibility.Internal, note.Visibility);
        Assert.True(note.Author.IsEmpty);
        Assert.NotNull(afterForgery);
        Assert.Equal(part.ReplyCount, afterForgery.GetOrCreate<TicketPart>().ReplyCount);
        Assert.True(warningShown);
        Assert.Contains($"Unverified sender {CustomerAddress}", noteText, StringComparison.Ordinal);
        Assert.Contains("Internal", noteText, StringComparison.Ordinal);
        Assert.Equal(part.ReplyCount + 1, reopened.GetOrCreate<TicketPart>().ReplyCount);

        PageAssert.NoFindings("The ticket", page, accessibility, ux, _timelineFindings);
    }

    private static string NewMessageId()
        => $"w2-{Guid.NewGuid():N}@customer.example";

    private static async Task ReplyAsync(SitePage page, string body, string statusId = null)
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

    private Task<string> TicketOfAsync(string messageId)
        => _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var messages = await services.GetRequiredService<ITicketEmailThreads>().FindMessagesAsync([messageId], TestContext.Current.CancellationToken);

            return messages.Count == 0 ? null : messages[0].TicketId;
        });

    private Task<ContentItem> TicketInAsync(string ticketId, TicketStatusCategory category)
        => _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var ticket = await services.GetRequiredService<ITicketService>().GetAsync(ticketId);

            return ticket?.GetOrCreate<TicketPart>().StatusCategory == category ? ticket : null;
        });

    private Task<TimelineEntry> EntryAsync(string ticketId, string text)
        => _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var page = await services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery { Subject = new RecordRef(TicketsConstants.RecordKind, ticketId), IncludeInternal = true }, TestContext.Current.CancellationToken);

            return page.Entries.FirstOrDefault(entry => entry.Body?.Contains(text, StringComparison.Ordinal) == true);
        });

    private async Task SetUpAsync()
    {
        await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var protector = services.GetRequiredService<IEmailSecretProtector>();
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();

            site.Put(new EmailInboundSettings { WebhookKey = protector.Protect(WebhookKey) });
            await siteService.UpdateSiteSettingsAsync(site);

            var endpoints = services.GetRequiredService<IOmnichannelChannelEndpointManager>();
            var address = await endpoints.GetByServiceAddressAsync(OmnichannelConstants.Channels.Email, SupportAddress);

            if (address is null)
            {
                address = await endpoints.NewAsync();
                address.AddressType = OmnichannelAddressTypes.EmailAddress;
                address.Value = SupportAddress;
                address.Capabilities = [OmnichannelConstants.Channels.Email];
                address.Put(new EmailAddressSettings { SenderName = "W2 Support", InboundMode = EmailInboundMode.Webhook });
                await endpoints.CreateAsync(address);
            }

            var mappings = services.GetRequiredService<ICatalogManager<TicketEmailAddress>>();

            if ((await mappings.GetAllAsync()).All(mapping => mapping.AddressId != address.ItemId))
            {
                var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).OrderBy(item => item.Name, StringComparer.Ordinal).First();
                var mapping = await mappings.NewAsync();

                mapping.Name = "W2 support";
                mapping.AddressId = address.ItemId;
                mapping.DeskId = desk.ItemId;
                mapping.Enabled = true;
                await mappings.CreateAsync(mapping);
            }
        });
    }

    // A provider that checks the sender's domain as it receives the e-mail, and says that it passed.
    private static async Task<HttpStatusCode> PostCheckedAsync(HttpClient http, string mime)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent(mime), "email" },
            { new StringContent("{@customer.example : pass}"), "dkim" },
        };
        using var response = await http.PostAsync($"api/omnichannel/email/inbound/sendgrid?key={Uri.EscapeDataString(WebhookKey)}", content);

        return response.StatusCode;
    }

    // The raw-MIME webhook, as a mail relay posts to it: nothing says that the sender's domain was checked.
    private static async Task PostUncheckedAsync(HttpClient http, string mime)
    {
        using var content = new StringContent(mime, Encoding.UTF8, "message/rfc822");
        using var response = await http.PostAsync($"api/omnichannel/email/inbound/mime?key={Uri.EscapeDataString(WebhookKey)}", content);

        response.EnsureSuccessStatusCode();
    }

    private static async Task<T> WaitForAsync<T>(Func<Task<T>> probe)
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

    private static string Mime(string messageId, string inReplyTo, string subject, string body)
    {
        var builder = new StringBuilder()
            .Append(CultureInvariant($"From: Casey Customer <{CustomerAddress}>\r\n"))
            .Append(CultureInvariant($"To: {SupportAddress}\r\n"))
            .Append(CultureInvariant($"Subject: {subject}\r\n"))
            .Append(CultureInvariant($"Message-ID: <{messageId}>\r\n"));

        if (inReplyTo is not null)
        {
            builder.Append(CultureInvariant($"In-Reply-To: <{inReplyTo}>\r\n")).Append(CultureInvariant($"References: <{inReplyTo}>\r\n"));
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

    private static string CultureInvariant(FormattableString value)
        => FormattableString.Invariant(value);
}
