using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Psa.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Psa.PlaywrightTests;

/// <summary>
/// From a customer's e-mail to "solved": a customer's e-mail, posted to the site's raw-MIME inbound webhook as a mail relay
/// would post it, opens a ticket on the desk its address is mapped to; an agent answers it in the browser; the customer's
/// reply, threaded by its <c>In-Reply-To</c>, joins the ticket; the agent solves it with a last reply.
/// </summary>
/// <remarks>
/// The test sets the site up through the host it runs on (an e-mail address with webhook delivery, the site's webhook key
/// and the address mapped to the first desk), so it is skipped against a running site named by
/// <see cref="PsaSiteFixture.SiteUrlVariable"/>. It signs in as the smoke test does.
/// </remarks>
public sealed class EmailToTicketWorkflowTests
{
    private const string SupportAddress = "support@w2.example";
    private const string WebhookKey = "w2-webhook-key-5c1d";

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(60);

    private readonly PsaSiteFixture _site;

    public EmailToTicketWorkflowTests(PsaSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task EmailToTicket_Reply_Solve()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The e-mail to ticket workflow sets the site up through its host, so it runs on the hosted site only.");
        }

        // Arrange: the address, the webhook key and the mapping.
        await SetUpAsync();

        using var http = new HttpClient { BaseAddress = _site.SiteUrl };
        var firstId = $"w2-{Guid.NewGuid():N}@customer.example";

        // Act 1: the customer's first e-mail arrives through the raw-MIME webhook.
        var posted = await PostMimeAsync(http, Mime(firstId, null, "Printer on floor 3 is jammed", "The printer near the kitchen shows error E42."));
        var ticketId = await WaitForAsync(() => _site.Host.InTenantAsync(_site.Tenant, services => services.GetRequiredService<ITicketEmailThreads>().FindTicketIdAsync([firstId])));

        // Act 2: the agent answers it in the browser.
        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();

        await SignInAsync(page);
        var ticketPage = await page.GotoAsync($"Admin/ticket/{ticketId}");
        var ticketText = await page.Locator("body").InnerTextAsync();

        await page.Locator("#ticket-reply-body").FillAsync("Please switch it off and on again; we are sending a technician.");
        await page.Locator("form:has(#ticket-reply-body) button[type='submit']").Last.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Act 3: the customer answers in the same thread.
        var replyId = $"w2-{Guid.NewGuid():N}@customer.example";
        await PostMimeAsync(http, Mime(replyId, firstId, "Re: Printer on floor 3 is jammed", "It works again, thank you."));
        await WaitForAsync(() => _site.Host.InTenantAsync(_site.Tenant, async services =>
            await services.GetRequiredService<ITicketEmailThreads>().FindTicketIdAsync([replyId]) == ticketId ? ticketId : null));

        // Act 4: the agent solves it with a last reply.
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var afterReply = await page.Locator("body").InnerTextAsync();
        var solved = await page.Locator("#ticket-reply-status option").Filter(new LocatorFilterOptions { HasText = "Solved" }).First.GetAttributeAsync("value");

        await page.Locator("#ticket-reply-body").FillAsync("Glad it works. Closing this request.");
        await page.Locator("#ticket-reply-status").SelectOptionAsync(solved);
        await page.Locator("form:has(#ticket-reply-body) button[type='submit']").Last.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var ticket = await WaitForAsync(() => _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var item = await services.GetRequiredService<ITicketService>().GetAsync(ticketId);

            return item?.GetOrCreate<TicketPart>().StatusCategory == TicketStatusCategory.Solved ? item : null;
        }));

        // Assert
        Assert.Equal(HttpStatusCode.OK, posted);
        Assert.True(ticketPage?.Ok, $"The ticket page answered {ticketPage?.Status}.");
        Assert.Contains("Printer on floor 3 is jammed", ticketText, StringComparison.Ordinal);
        Assert.Contains("error E42", ticketText, StringComparison.Ordinal);
        Assert.Contains("It works again, thank you.", afterReply, StringComparison.Ordinal);
        Assert.Contains("sending a technician", afterReply, StringComparison.Ordinal);

        var part = ticket.GetOrCreate<TicketPart>();
        Assert.Equal("Email", part.Channel);
        Assert.Equal("customer@customer.example", part.RequesterContact.Email);
        Assert.True(part.ReplyCount >= 3, $"The ticket has {part.ReplyCount} public replies.");
        Assert.NotNull(part.SolvedUtc);
    }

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

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();

        try
        {
            await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
        }
        catch (TimeoutException)
        {
            Assert.Fail($"The sign-in did not leave the login page: {await page.Locator("body").InnerTextAsync()}");
        }
    }

    private static async Task<HttpStatusCode> PostMimeAsync(HttpClient http, string mime)
    {
        using var content = new StringContent(mime, Encoding.UTF8, "message/rfc822");
        using var response = await http.PostAsync($"api/omnichannel/email/inbound/mime?key={Uri.EscapeDataString(WebhookKey)}", content);

        return response.StatusCode;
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
            .Append("From: Casey Customer <customer@customer.example>\r\n")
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
