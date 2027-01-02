using CrestApps.Core.Services;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ServiceLevels.Core.Services;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// Escalation end to end in the browser: an administrator sets up the desk's escalation chain in the
/// browser; a ticket comes in with service-level targets; its first-response target reaches its warning point and the
/// service-level monitor raises the warning, which runs the escalation step; the agent sees the escalation on the
/// ticket's page and solves the ticket from the composer.
/// </summary>
public sealed class ServiceOperationsW4Tests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public ServiceOperationsW4Tests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task Ticket_SlaWarning_Escalation_Solve()
    {
        _site.SkipWhenUnavailable();

        if (!_site.IsHosted)
        {
            Assert.Skip("W4 moves a timer's warning point into the past inside the site, so it runs on the site the run hosts, not on " + ProfessionalServicesSiteFixture.SiteUrlVariable + ".");
        }

        // Arrange: a ticket on a desk with a service-level policy, as it comes in.
        var (ticketId, number, deskId) = await _site.InSiteAsync(async services =>
        {
            var desks = await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync();
            var desk = desks.FirstOrDefault(item => !string.IsNullOrEmpty(item.ServiceLevelPolicyId)) ?? desks.First();
            var created = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
            {
                Subject = "W4: the mail server is down",
                Body = "Nobody at the office can send mail since this morning.",
                DeskId = desk.ItemId,
                Channel = TicketsConstants.Channels.Agent,
            });

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            return (created.Ticket.ContentItemId, created.Ticket.GetOrCreate<TicketPart>().Number, desk.ItemId);
        });

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        await SignInAsync(page);

        // Act 1: the administrator sets up the desk's escalation chain under Service Desk > Escalations.
        await page.GotoAsync("Admin/tickets/escalations/create");
        await page.Locator("input[name$='.Name']").First.FillAsync("W4 escalations");
        await page.Locator("select[name$='.DeskId']").SelectOptionAsync(deskId);
        await page.Locator("[data-repeater-add]").ClickAsync();
        var step = page.Locator("[data-repeater-row]").Last;
        await step.Locator("input[name$='.Name']").FillAsync("W4 raise the level");
        await step.Locator("select[name$='.Trigger']").SelectOptionAsync(nameof(TicketEscalationTrigger.Warning));
        await step.Locator("input[name$='.RaiseLevel'][type='checkbox']").CheckAsync();
        await page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await page.WaitForURLAsync(url => url.EndsWith("/Admin/tickets/escalations", StringComparison.OrdinalIgnoreCase));
        var chains = await page.Locator("body").InnerTextAsync();

        // Act 2: the first-response target reaches its warning point, and the service-level monitor raises it.
        var warned = await _site.InSiteAsync(async services =>
        {
            var clock = services.GetRequiredService<global::OrchardCore.Modules.IClock>();
            var subject = new RecordRef(TicketsConstants.RecordKind, ticketId);
            var timer = (await services.GetRequiredService<IServiceLevelTracker>().GetTimersAsync(subject, activeOnly: true))
                .FirstOrDefault(item => item.Metric == ServiceLevelMetrics.FirstResponse);

            Assert.True(timer is not null, "The ticket has no running first-response target; its desk needs a service-level policy.");

            timer.WarnAtUtc = clock.UtcNow.AddMinutes(-1);
            await services.GetRequiredService<IServiceLevelTimerStore>().UpdateAsync(timer);
            await services.GetRequiredService<IServiceLevelTimerStore>().FlushAsync();

            return await services.GetRequiredService<ServiceLevelMonitor>().CheckAsync();
        });

        // Act 3: the agent opens the ticket, sees the escalation, and solves it from the composer.
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var ticketPage = await page.Locator("body").InnerTextAsync();
        var solved = await _site.InSiteAsync(async services => (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync()).First(status => status.Category == TicketStatusCategory.Solved));
        await page.Locator("#ticket-reply-body").FillAsync("The mail server is back: its disk was full. Mail is flowing again.");
        await page.Locator("#ticket-reply-status").SelectOptionAsync(solved.ItemId);
        await page.Locator("form:has(#ticket-reply-body) button[type='submit']").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains($"/Admin/ticket/{ticketId}", StringComparison.OrdinalIgnoreCase));
        var after = await _site.InSiteAsync(async services => (await services.GetRequiredService<ITicketService>().GetAsync(ticketId)).GetOrCreate<TicketPart>());

        // Assert
        Assert.Contains("W4 escalations", chains, StringComparison.Ordinal);
        Assert.True(warned > 0, "The service-level monitor raised no warning.");
        Assert.Contains(number, ticketPage, StringComparison.Ordinal);
        Assert.Contains("W4 raise the level", ticketPage, StringComparison.Ordinal);
        Assert.Equal(1, after.EscalationLevel);
        Assert.Equal(TicketStatusCategory.Solved, after.StatusCategory);
        Assert.Contains($"escalation:", string.Join(" ", after.RunKeys), StringComparison.Ordinal);
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
