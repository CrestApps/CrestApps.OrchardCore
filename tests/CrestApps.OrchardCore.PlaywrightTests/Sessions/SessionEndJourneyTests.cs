using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.Core.Services;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Entities;
using OrchardCore.Settings;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.PlaywrightTests.Sessions;

/// <summary>
/// What a person sees when their session ends while a page stays open: the page says so, keeps what they typed or did,
/// and goes on once they signed in again on another tab. An agent is offline to routing in the meantime, and a
/// technician's changes wait on the device.
/// </summary>
public sealed class SessionEndJourneyTests
{
    private const string Notice = "[data-session-notice-region]";

    private readonly SiteFixture _site;

    public SessionEndJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task IdleAgent_IsToldTheSessionEnded_TakesNoWork_AndGoesOnAfterSigningIn(string viewportName)
    {
        // Arrange: an agent with a page open. The session has half a minute left, which opening the page doesn't change.
        var tenant = await CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice, TelephonyConstants.Feature.SoftPhone);
        await using var page = await OpenAsync(tenant, viewportName);
        await page.GotoAsync("Admin/Settings/general", LoadState.Load);
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddSeconds(-30));
        await page.GotoAsync("Admin/Settings/general", LoadState.Load);
        var typed = page.Page.Locator("input[name$='SiteName']");
        await typed.FillAsync("Typed before the session ended");
        await WaitForOnlineAsync(tenant, true);
        var before = await FindingsAsync(page);

        // Act: the agent does nothing until the session ends.
        await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Your session ended.", new() { Timeout = 90_000 });

        // Assert: they are no longer offered calls, the notice covers nothing, and what they typed is still there.
        await WaitForOnlineAsync(tenant, false);
        await Assertions.Expect(typed).ToHaveValueAsync("Typed before the session ended");
        await AssertCoversNothingAsync(page);
        await CheckAsync(page, "session-ended-agent", before);

        // Act: they sign in with the notice's link, by keyboard, and come back.
        await SignInFromNoticeAsync(page);

        // Assert: the page goes on where it was, and the agent is back.
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        await Assertions.Expect(typed).ToHaveValueAsync("Typed before the session ended");
        await WaitForOnlineAsync(tenant, true);
        await page.ScreenshotAsync("session-ended-agent-signed-in");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Technician_IsToldToSignIn_AndTheirChangesAreSentAfterwards(string viewportName)
    {
        // Arrange: a technician with today's visit on screen, whose session ended since.
        var tenant = await CreateTenantAsync(DispatchConstants.Features.Mobile);
        var visitId = await CreateVisitAsync(tenant);
        await using var page = await OpenAsync(tenant, viewportName);
        await page.GotoAsync("Admin/my-work/field", LoadState.Load);
        var badge = page.Page.Locator("[data-field-sync]");
        await page.Page.GetByText("The boiler bangs").First.ClickAsync();
        var onMyWay = page.Page.GetByRole(AriaRole.Button, new() { Name = "On my way", Exact = true });
        await onMyWay.WaitForAsync();
        var before = await FindingsAsync(page);
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddMinutes(-31));

        // Act
        await onMyWay.ClickAsync();

        // Assert: the change is on the device, waiting for the technician to sign in.
        await Assertions.Expect(badge).ToHaveTextAsync("Sign in to send your changes");
        await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Your session ended.");
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Button, new() { Name = "Arrived", Exact = true })).ToBeVisibleAsync();
        Assert.Equal(VisitStatus.Dispatched, await VisitStatusAsync(tenant, visitId));
        await AssertCoversNothingAsync(page);
        await CheckAsync(page, "session-ended-technician", before);

        // Act
        await SignInFromNoticeAsync(page);

        // Assert
        await Assertions.Expect(badge).ToContainTextAsync("Updated", new() { Timeout = 30_000 });
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        Assert.Equal(VisitStatus.EnRoute, await VisitStatusAsync(tenant, visitId));
        await page.ScreenshotAsync("session-ended-technician-signed-in");
    }

    private async Task<TestTenant> CreateTenantAsync(params string[] features)
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        // A tenant of its own: the session policy would sign out the other journeys. Its limit is the shortest there is.
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, [.. features, UsersConstants.Feature.SessionPolicy]);

        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var sites = services.GetRequiredService<ISiteService>();
            var settings = await sites.LoadSiteSettingsAsync();
            settings.Put(new SessionPolicySettings { IdleMinutes = 1, AbsoluteHours = 12 });
            await sites.UpdateSiteSettingsAsync(settings);
        });

        return tenant;
    }

    private async Task<SitePage> OpenAsync(TestTenant tenant, string viewportName)
    {
        var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }

    // Puts a session last used at a time in the browser, in place of the one it has.
    private async Task SetSessionAsync(SitePage page, TestTenant tenant, DateTimeOffset lastSeen)
    {
        var (name, cookies) = await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateSessionCookieAsync(services, TestSiteLogin.UserName, lastSeen.AddMinutes(-5), lastSeen));
        var current = (await page.Context.CookiesAsync()).First(cookie => cookie.Name.StartsWith(name, StringComparison.Ordinal));

        foreach (var cookie in (await page.Context.CookiesAsync()).Where(cookie => cookie.Name.StartsWith(name, StringComparison.Ordinal)))
        {
            await page.Context.ClearCookiesAsync(new() { Name = cookie.Name });
        }

        await page.Context.AddCookiesAsync(cookies.Select(cookie => cookie.Split('=', 2)).Select(parts => new Cookie
        {
            Name = parts[0],
            Value = parts[1],
            Domain = current.Domain,
            Path = current.Path,
            HttpOnly = true,
        }));
    }

    // The keyboard reaches the notice's link, which opens the sign-in page on a tab of its own.
    private static async Task SignInFromNoticeAsync(SitePage page)
    {
        var link = page.Page.Locator($"{Notice} a");
        await link.FocusAsync();
        await Assertions.Expect(link).ToBeFocusedAsync();
        var tab = await page.Context.RunAndWaitForPageAsync(() => page.Page.Keyboard.PressAsync("Enter"));
        await tab.Locator("input[name='LoginForm.UserName']").FillAsync(TestSiteLogin.UserName);
        await tab.Locator("input[name='LoginForm.Password']").FillAsync(TestSiteLogin.Password);
        await tab.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await Assertions.Expect(tab.GetByRole(AriaRole.Heading, new() { Name = "You're signed in" }).First).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await tab.CloseAsync();
        await page.Page.BringToFrontAsync();

        // A headless browser reports no change of the focused tab.
        await page.Page.EvaluateAsync("() => window.dispatchEvent(new Event('focus'))");
    }

    private static async Task AssertCoversNothingAsync(SitePage page)
    {
        var covered = await page.Page.EvaluateAsync<string>("""
            () => {
                const region = document.querySelector('[data-session-notice-region]');
                const covers = element => {
                    const notice = region.getBoundingClientRect();
                    const box = element.getBoundingClientRect();
                    return box.height > 0 && box.top < notice.bottom - 1 && box.bottom > notice.top + 1
                        ? `${element.tagName}.${element.className} at ${box.top}-${box.bottom}, the notice at ${notice.top}-${notice.bottom}, scrolled ${window.scrollY}`
                        : '';
                };

                // The field the person is in, wherever the page is scrolled to.
                const field = document.activeElement !== document.body ? covers(document.activeElement) : '';

                // The rest once the page is at its top: the notice takes its own room.
                window.scrollTo({ top: 0, behavior: 'instant' });
                const next = region.nextElementSibling ? covers(region.nextElementSibling) : '';
                return field || next || (region.getBoundingClientRect().right > window.innerWidth ? 'wider than the page' : '');
            }
            """);

        Assert.True(covered.Length == 0, $"The notice covers the page's content: {covered}");
    }

    private static async Task<string[]> FindingsAsync(SitePage page)
        => [.. await page.CheckAccessibilityAsync(), .. await page.CheckUxAsync()];

    // The refused requests are what the journey is about; anything else that went wrong isn't.
    private static async Task CheckAsync(SitePage page, string name, string[] before)
    {
        await page.ScreenshotAsync(name);
        var findings = (await FindingsAsync(page)).Except(before, StringComparer.Ordinal).ToArray();
        Assert.True(findings.Length == 0, $"{name} ({page.Viewport}):{Environment.NewLine}{string.Join(Environment.NewLine, findings)}");

        var problems = page.Problems.Where(problem => problem.StartsWith("script:", StringComparison.Ordinal)).ToArray();
        Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems));

        // The dark colors of the page as it is, to look at.
        await page.Page.EvaluateAsync("() => document.documentElement.setAttribute('data-bs-theme', 'dark')");
        await page.Page.WaitForTimeoutAsync(500);
        await page.ScreenshotAsync(name + "-dark");
        var dark = (await page.CheckAccessibilityAsync()).Where(finding => finding.Contains("session-notice", StringComparison.Ordinal)).ToArray();
        Assert.True(dark.Length == 0, string.Join(Environment.NewLine, dark));
        await page.Page.EvaluateAsync("() => document.documentElement.setAttribute('data-bs-theme', 'light')");
    }

    private async Task WaitForOnlineAsync(TestTenant tenant, bool expected)
    {
        var online = !expected;

        for (var attempt = 0; attempt < 60 && online != expected; attempt++)
        {
            online = await _site.Host.InTenantAsync(tenant.Name, async services =>
            {
                var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);
                var userId = await services.GetRequiredService<UserManager<IUser>>().GetUserIdAsync(user);

                return (await services.GetRequiredService<IAgentSessionService>().BuildSnapshotAsync(userId, TestContext.Current.CancellationToken)).IsOnline;
            });

            if (online != expected)
            {
                await Task.Delay(500, TestContext.Current.CancellationToken);
            }
        }

        Assert.Equal(expected, online);
    }

    // The administrator is a technician with a visit in an hour.
    private Task<string> CreateVisitAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var users = services.GetRequiredService<UserManager<IUser>>();
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.NewAsync(cancellationToken: cancellationToken);
            member.DisplayName = "Tess Technician";
            member.UserId = await users.GetUserIdAsync(await users.FindByNameAsync(TestSiteLogin.UserName));
            member.TimeZoneId = "UTC";
            member.Status = StaffStatus.Active;
            member.Capabilities.Add(DispatchConstants.TechnicianCapability);
            await staff.CreateAsync(member, cancellationToken);

            var types = services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>();
            var type = await types.NewAsync(cancellationToken: cancellationToken);
            type.Name = "Repair";
            await types.CreateAsync(type, cancellationToken);

            var created = await services.GetRequiredService<WorkOrderService>().CreateAsync(new WorkOrder { Summary = "The boiler bangs", TypeId = type.ItemId }, "tester", cancellationToken);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var dispatch = services.GetRequiredService<IDispatchService>();
            var visits = await dispatch.ListForWorkOrderAsync(created.WorkOrder.ItemId, cancellationToken);
            var visit = visits.Count > 0 ? visits[0] : (await dispatch.CreateAsync(created.WorkOrder, "tester", cancellationToken)).Visit;
            var now = services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow;
            visit.WorkerIds = [member.ItemId];
            visit.LeadWorkerId = member.ItemId;
            visit.StartUtc = now.AddMinutes(1);
            visit.EndUtc = now.AddMinutes(61);
            visit.Status = VisitStatus.Dispatched;
            await services.GetRequiredService<ServiceVisitStore>().UpdateAsync(visit, cancellationToken);

            return visit.ItemId;
        });

    private Task<VisitStatus> VisitStatusAsync(TestTenant tenant, string visitId)
        => _site.Host.InTenantAsync(tenant.Name, async services => (await services.GetRequiredService<IDispatchService>().FindAsync(visitId, TestContext.Current.CancellationToken)).Status);
}
