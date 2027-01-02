using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.PlaywrightTests.ProfessionalServices;

/// <summary>
/// The client portal's approvals in the CrestApps Theme: an account's portal administrator reads on the portal how many
/// requests wait for them, opens the list, is told to say why when they refuse without a comment, and decides each one,
/// whichever status it waits in. Every page is checked in light and dark mode.
/// </summary>
public sealed class PortalApprovalsJourneyTests
{
    private const string PortalFeature = "CrestApps.OrchardCore.ProfessionalServices.Portal";
    private const string SiteTheme = "CrestApps.OrchardCore.CrestAppsTheme";

    private readonly SiteFixture _site;
    private string _tenant;

    public PortalApprovalsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task PortalAdministrator_SeesHowManyRequestsWait_AndDecidesEachOfThem(string viewportName)
    {
        // Arrange: three requests wait for the administrator, one of them in an open status, and one waits for somebody else.
        // The portal has a tenant of its own, since it turns on the rate limits, which would count the other journeys' sign-ins.
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PortalFeature, AccountsConstants.MembersFeature, SiteTheme);
        _tenant = tenant.Name;
        await _site.Host.RunRecipeAsync(_tenant, new JsonObject
        {
            ["name"] = "PortalSiteTheme",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Themes", ["Site"] = SiteTheme }),
        });

        await using var portal = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userName = "ana" + suffix;
        var userId = await InSiteAsync(services => OrchardTestHost.CreateUserAsync(services, userName));
        var accountId = await CreateAccountAsync("Contoso " + suffix, userId, userName);
        var laptop = await CreateWaitingTicketAsync(accountId, "New laptop for a colleague who starts on Monday", userId);
        var access = await CreateWaitingTicketAsync(accountId, "Access to the finance folder", userId, TicketStatusCategory.Open);
        var phone = await CreateWaitingTicketAsync(accountId, "Replacement phone", userId);
        var somebodyElses = await CreateWaitingTicketAsync(accountId, "Second screen", "somebody-else");

        await portal.SignInAsync(userName, TestSiteLogin.Password);

        // Act and assert: the portal says how many wait.
        await GotoAsync(portal, "portal");
        var banner = portal.Page.Locator(".professional-services-portal .alert");
        await Assertions.Expect(banner).ToContainTextAsync("Requests waiting for your approval: 3.");
        await CheckInBothModesAsync(portal, "portal", "portal-approvals-banner");

        // Act and assert: the list holds the same three.
        await banner.GetByRole(AriaRole.Link).ClickAsync();
        await portal.Page.WaitForURLAsync(url => url.EndsWith("/portal/approvals", StringComparison.OrdinalIgnoreCase));
        await portal.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(portal.Page.Locator(".professional-services-portal-approval")).ToHaveCountAsync(3);
        await Assertions.Expect(Request(portal, laptop)).ToBeVisibleAsync();
        await Assertions.Expect(Request(portal, access)).ToBeVisibleAsync();
        await Assertions.Expect(Request(portal, phone)).ToBeVisibleAsync();
        await Assertions.Expect(Request(portal, somebodyElses)).ToHaveCountAsync(0);
        await CheckInBothModesAsync(portal, "portal/approvals", "portal-approvals-list");

        // Act and assert: a refusal needs a reason, and nothing is decided without one.
        await DecideAsync(portal, laptop, "Refuse");
        await Assertions.Expect(portal.Page.GetByText("Say why the request isn't approved; the requester reads it.")).ToBeVisibleAsync();
        await Assertions.Expect(portal.Page.Locator(".professional-services-portal-approval")).ToHaveCountAsync(3);
        await CheckAsync(portal, "portal/approvals after a refusal without a reason", "portal-approvals-reason");

        // Act and assert: with a reason it is refused, by keyboard alone from its comment.
        await Request(portal, laptop).GetByLabel("Comment").FillAsync("We have a spare one.");
        await portal.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(Request(portal, laptop).GetByRole(AriaRole.Button, new() { Name = "Approve", Exact = true })).ToBeFocusedAsync();
        await portal.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(Request(portal, laptop).GetByRole(AriaRole.Button, new() { Name = "Refuse", Exact = true })).ToBeFocusedAsync();
        await portal.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Request(portal, laptop)).ToHaveCountAsync(0);
        await Assertions.Expect(portal.Page.Locator(".professional-services-portal-approval")).ToHaveCountAsync(2);

        // Act and assert: the count follows.
        await GotoAsync(portal, "portal");
        await Assertions.Expect(banner).ToContainTextAsync("Requests waiting for your approval: 2.");

        // Act and assert: the others are approved, and nothing is left to decide.
        await GotoAsync(portal, "portal/approvals");
        await DecideAsync(portal, access, "Approve");
        await Assertions.Expect(portal.Page.Locator(".professional-services-portal-approval")).ToHaveCountAsync(1);
        await DecideAsync(portal, phone, "Approve");
        await Assertions.Expect(portal.Page.Locator(".professional-services-portal-approval")).ToHaveCountAsync(0);
        await GotoAsync(portal, "portal/approvals");
        await Assertions.Expect(portal.Page.GetByText($"No request of Contoso {suffix} waits for your approval.")).ToBeVisibleAsync();
        await CheckInBothModesAsync(portal, "portal/approvals with nothing waiting", "portal-approvals-empty");

        await GotoAsync(portal, "portal");
        await Assertions.Expect(banner).ToHaveCountAsync(0);

        Assert.Equal(TicketApprovalState.Rejected, await ApprovalStateAsync(laptop.Id));
        Assert.Equal(TicketApprovalState.Approved, await ApprovalStateAsync(access.Id));
        Assert.Equal(TicketApprovalState.Approved, await ApprovalStateAsync(phone.Id));
        Assert.Equal(TicketApprovalState.Pending, await ApprovalStateAsync(somebodyElses.Id));
    }

    private static ILocator Request(SitePage page, (string Id, string Number) ticket)
        => page.Page.Locator($".professional-services-portal-approval[data-number='{ticket.Number}']");

    private static async Task DecideAsync(SitePage page, (string Id, string Number) ticket, string button)
    {
        await Request(page, ticket).GetByRole(AriaRole.Button, new() { Name = button, Exact = true }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task GotoAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    // The visitor has picked no color mode, so the theme follows the browser's.
    private static async Task CheckInBothModesAsync(SitePage page, string name, string screenshot)
    {
        foreach (var (scheme, mode) in new[] { (ColorScheme.Light, "light"), (ColorScheme.Dark, "dark") })
        {
            await page.Page.EmulateMediaAsync(new() { ColorScheme = scheme });
            await page.Page.ReloadAsync();
            await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", mode);
            await CheckAsync(page, $"{name} ({mode})", $"{screenshot}-{mode}");
        }

        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await page.Page.ReloadAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private Task<T> InSiteAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _site.Host.InTenantAsync(_tenant, operation);

    private Task<string> CreateAccountAsync(string name, string administratorId, string administratorName)
        => InSiteAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = name;
            account.Apply(new AccountMembersPart
            {
                Members = [new AccountMember { UserId = administratorId, UserName = administratorName, Email = administratorName + "@example.com", Role = AccountMemberRole.Admin }],
            });

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

    private async Task<(string Id, string Number)> CreateWaitingTicketAsync(string accountId, string subject, string approverId, TicketStatusCategory waitingIn = TicketStatusCategory.Pending)
    {
        var ticketId = await InSiteAsync(async services =>
        {
            var desks = await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(TestContext.Current.CancellationToken);
            var result = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
            {
                Subject = subject,
                Body = subject,
                DeskId = desks.First(desk => desk.Audience == TicketDeskAudience.Customers).ItemId,
                Channel = TicketsConstants.Channels.Portal,
                AccountId = accountId,
            }, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Ticket.ContentItemId;
        });

        return await InSiteAsync(async services =>
        {
            var statuses = await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(TestContext.Current.CancellationToken);
            var result = await services.GetRequiredService<ITicketService>().StartApprovalAsync(
                ticketId,
                [new TicketApprovalStep { Name = "Customer", ApproverIds = [approverId] }],
                statuses.First(status => status.Category == waitingIn).ItemId,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return (ticketId, result.Ticket.GetOrCreate<TicketPart>().Number);
        });
    }

    private Task<TicketApprovalState?> ApprovalStateAsync(string ticketId)
        => InSiteAsync(async services => (await services.GetRequiredService<ITicketService>().GetAsync(ticketId)).GetOrCreate<TicketPart>().Approval?.State);
}
