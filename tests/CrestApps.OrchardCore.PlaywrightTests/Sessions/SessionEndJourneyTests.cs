using System.Text.RegularExpressions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.Core.Services;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.Workforce.ContactCenter;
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
/// <remarks>
/// These journeys wait for almost half an hour of real idle time. Each has a tenant, and so a database, of its own, so they
/// are a collection of their own that runs beside the journeys of the shared tenant.
/// </remarks>
[Collection(nameof(SessionEndJourneyTests))]
public sealed class SessionEndJourneyTests
{
    private const string Notice = "[data-session-notice-region]";

    private readonly SiteFixture _site;
    private BrowserContextCookiesResult _issued;

    public SessionEndJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task IdleAgent_IsToldTheSessionEnded_TakesNoWork_AndGoesOnAfterSigningIn(string viewportName)
    {
        // Arrange: an agent with a page open, whose session ends a minute after that.
        var tenant = await CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice, TelephonyConstants.Feature.SoftPhone);
        await using var page = await OpenAsync(tenant, viewportName);
        await page.GotoAsync("Admin/Settings/general", LoadState.Load);
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddSeconds(-30));
        await page.GotoAsync("Admin/Settings/general", LoadState.Load);
        var typed = page.Page.Locator("input[name$='SiteName']");
        await typed.FillAsync("Typed before the session ended");
        await WaitForOnlineAsync(tenant, true);
        var queueId = await SignInToQueueAsync(tenant);
        var presence = page.Page.Locator("[data-cc-handle-label]");
        await Assertions.Expect(presence).ToHaveTextAsync("Available", new() { Timeout = 30_000 });
        var before = await FindingsAsync(page);

        // Act: the agent does nothing until the session ends.
        await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Your session ended.", new() { Timeout = 90_000 });

        // Assert: they are no longer offered calls, the notice covers nothing, and what they typed is still there.
        await Assertions.Expect(presence).ToHaveTextAsync("Offline");
        await WaitForOnlineAsync(tenant, false);
        var agent = await FindAgentAsync(tenant);

        for (var attempt = 0; attempt < 20 && agent.PresenceStatus != AgentPresenceStatus.Offline; attempt++)
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
            agent = await FindAgentAsync(tenant);
        }

        Assert.Equal(AgentPresenceStatus.Offline, agent.PresenceStatus);
        Assert.Equal([queueId], agent.QueueIds);
        await Assertions.Expect(typed).ToHaveValueAsync("Typed before the session ended");
        await AssertCoversNothingAsync(page);
        await CheckAsync(page, "session-ended-agent", before);

        // Act: they sign in with the notice's link, by keyboard, and come back.
        await SignInFromNoticeAsync(page);

        // Assert: the page goes on where it was, and the agent is back.
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        await Assertions.Expect(typed).ToHaveValueAsync("Typed before the session ended");
        await WaitForOnlineAsync(tenant, true);

        // Act: they say on the phone that they are available again.
        await page.Page.Locator("[data-telephony-toggle]").ClickAsync();
        await page.Page.Locator("[data-contact-center-presence-toggle]").ClickAsync();
        await page.Page.Locator("[data-contact-center-presence-form] [data-presence-status='Available']").ClickAsync();

        // Assert: in the queue they were in.
        await Assertions.Expect(presence).ToHaveTextAsync("Available");
        agent = await FindAgentAsync(tenant);
        Assert.Equal(AgentPresenceStatus.Available, agent.PresenceStatus);
        Assert.Equal([queueId], agent.QueueIds);
        await page.ScreenshotAsync("session-ended-agent-signed-in");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AgentOnACall_KeepsTheirCallButtons_AndIsSignedOutTheIdleTimeAfterIt(string viewportName)
    {
        // Arrange: an agent on a call, whose session may sit idle for a minute.
        var tenant = await CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice, TelephonyConstants.Feature.SoftPhone);
        var callId = await CreateCallAsync(tenant);
        await using var page = await OpenAsync(tenant, viewportName);
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow);
        await page.GotoAsync("Admin/Settings/general", LoadState.Load);
        var hold = page.Page.Locator("[data-telephony-hold]");
        var notice = page.Page.Locator(Notice);

        if (!await hold.IsVisibleAsync())
        {
            await page.Page.Locator("[data-telephony-toggle]").ClickAsync();
        }

        await Assertions.Expect(hold).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await WaitForOnlineAsync(tenant, true);

        // Act: they only talk, for longer than the idle minute.
        await page.Page.WaitForTimeoutAsync(80_000);

        // Assert: nothing changed, and the buttons still reach the call.
        await Assertions.Expect(notice).ToBeEmptyAsync();
        await WaitForOnlineAsync(tenant, true);
        await page.ScreenshotAsync("agent-on-a-call");
        await hold.ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-telephony-resume]")).ToBeVisibleAsync();
        Assert.Equal(CallState.OnHold, TestPhoneProvider.GetState(callId));

        // Act: the call waits on hold for as long, and then the other side hangs up.
        await page.Page.WaitForTimeoutAsync(80_000);
        await Assertions.Expect(notice).ToBeEmptyAsync();
        TestPhoneProvider.SetState(callId, CallState.Disconnected);
        await Assertions.Expect(page.Page.Locator("[data-telephony-resume]")).ToBeHiddenAsync(new() { Timeout = 30_000 });

        // Assert: the idle minute starts there.
        await page.Page.WaitForTimeoutAsync(40_000);
        await Assertions.Expect(notice).ToBeEmptyAsync();
        await Assertions.Expect(notice).ToContainTextAsync("Your session ended.", new() { Timeout = 90_000 });
        await WaitForOnlineAsync(tenant, false);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ADispatchBoardThatLostTheNetwork_SaysSo_ComesBack_AndLearnsThatItsSessionEnded(string viewportName)
    {
        // Arrange: a board whose live connection the test can cut.
        var tenant = await CreateTenantAsync(DispatchConstants.Features.Dispatch, OrchardCoreFeatureIds.SignalR);
        await using var page = await OpenAsync(tenant, viewportName);
        IWebSocketRoute socket = null;
        await page.Page.RouteWebSocketAsync(new Regex("/DispatchHub"), route =>
        {
            route.ConnectToServer();
            socket = route;
        });
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddMinutes(10));
        await page.GotoAsync("Admin/dispatch/board", LoadState.Load);
        var live = page.Page.Locator("[data-board-live]");
        await Assertions.Expect(live).ToHaveTextAsync("Live");

        // Act: the network goes, for longer than SignalR tries to connect again.
        await page.Context.SetOfflineAsync(true);
        await socket.CloseAsync();
        await Assertions.Expect(live).ToHaveTextAsync("Updates every minute");
        await page.Page.WaitForTimeoutAsync(50_000);

        // Assert: the board doesn't claim to be live, and nobody's session ended.
        await Assertions.Expect(live).ToHaveTextAsync("Updates every minute");
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        await page.ScreenshotAsync("dispatch-board-offline");

        // Act
        await page.Context.SetOfflineAsync(false);

        // Assert
        await Assertions.Expect(live).ToHaveTextAsync("Live", new() { Timeout = 60_000 });

        // Act: the session ends while the network is away, so nothing can tell the page.
        await page.Context.SetOfflineAsync(true);
        await socket.CloseAsync();
        await Assertions.Expect(live).ToHaveTextAsync("Updates every minute");
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddMinutes(-31));
        await page.Page.WaitForTimeoutAsync(5_000);
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        await page.Context.SetOfflineAsync(false);

        // Assert
        await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Your session ended.", new() { Timeout = 30_000 });
        await page.ScreenshotAsync("session-ended-after-offline");

        // Act: the person signs in on another device's window of the same browser, and nobody touches this one.
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow);

        // Assert: it goes on by itself.
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync(new() { Timeout = 60_000 });
        await Assertions.Expect(live).ToHaveTextAsync("Live", new() { Timeout = 60_000 });
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task SomeoneInAnAIChat_StaysSignedInWhileTheyType_AndKeepsTheirMessageWhenTheSessionEnds(string viewportName)
    {
        // Arrange: no AI answers on this site. What matters is where the message is.
        const string Message = "Which visits are late today?";
        var tenant = await CreateTenantAsync(AIConstants.Feature.Chat, AIConstants.Feature.ChatInteractions);
        var profileId = await CreateChatProfileAsync(tenant);
        await using var page = await OpenAsync(tenant, viewportName);

        foreach (var (name, path, box, app) in new[]
        {
            ("chat", $"Admin/ai/chat/session/{profileId}", "[data-coreai-chat-config]", "__coreAIChatApp"),
            ("chat-interaction", "Admin/ai/chat/interaction/chat", "[data-chat-interaction-config]", "__chatInteractionApp"),
        })
        {
            await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow);
            await page.GotoAsync(path, LoadState.Load);
            var input = page.Page.Locator("textarea.chat-user-prompt-input");
            var isConnected = $"() => document.querySelector('{box}')?.{app}?.connection?.state === 'Connected'";
            await page.Page.WaitForFunctionAsync(isConnected);

            // A finding names a box with what it holds, so the page is checked first with the message it holds at the end.
            await input.FillAsync(Message);
            var before = await FindingsAsync(page);
            await input.FillAsync(string.Empty);

            // Act: they write for longer than the idle minute, and nothing else asks the server for anything.
            await input.ClickAsync();

            for (var second = 0; second < 80; second += 4)
            {
                await page.Page.Keyboard.TypeAsync("a ");
                await page.Page.WaitForTimeoutAsync(4_000);
            }

            // Assert
            await page.Page.EvaluateAsync("() => window.crestAppsSession.check()");
            await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
            Assert.True(await page.Page.EvaluateAsync<bool>(isConnected), $"The {name} lost its connection while the person typed.");

            // Act: the session ends, and they send their message.
            await input.FillAsync(Message);
            await page.Page.WaitForTimeoutAsync(6_000);
            await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddMinutes(-31));
            await input.PressAsync("Enter");

            // Assert: it is still in the box, nothing was sent, and the keyboard is on the way to sign in.
            await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Your session ended.");
            await Assertions.Expect(input).ToHaveValueAsync(Message);
            await Assertions.Expect(page.Page.Locator($"{Notice} a")).ToBeFocusedAsync();
            await Assertions.Expect(page.Page.Locator(".ai-chat-message-item", new() { HasText = Message })).ToHaveCountAsync(0);
            await CheckAsync(page, $"session-ended-{name}", before);

            // Act: they sign in, come back and send it.
            await SignInFromNoticeAsync(page);
            await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
            await page.Page.WaitForFunctionAsync(isConnected);
            await input.PressAsync("Enter");

            // Assert
            await Assertions.Expect(input).ToHaveValueAsync(string.Empty);
            await Assertions.Expect(page.Page.GetByText(Message).First).ToBeVisibleAsync();
        }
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

        // A page made for another technician, such as one left open when someone else signed in, sends nothing as this one.
        var refused = await page.Page.EvaluateAsync<int>(
            """
            async () => {
                const api = document.querySelector('[data-api-url]').dataset.apiUrl;
                const token = await (await fetch(api + '/token')).json();
                const response = await fetch(api + '/sync', { method: 'POST', headers: { 'Content-Type': 'application/json', [token.header]: token.token }, body: JSON.stringify({ workerId: 'another-technician', commands: [] }) });

                return response.status;
            }
            """);
        Assert.Equal(409, refused);
        var before = await FindingsAsync(page);

        // Without a network the badge says so: that isn't a reason to sign in.
        await page.Context.SetOfflineAsync(true);
        await Assertions.Expect(badge).ToHaveTextAsync("Offline");
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        await page.Context.SetOfflineAsync(false);
        await Assertions.Expect(badge).ToContainTextAsync("Updated", new() { Timeout = 30_000 });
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

        // Act: a colleague signs in on the same device.
        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateUserAsync(services, "colleague", "Administrator"));
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow, "colleague");
        await page.Page.EvaluateAsync("() => window.crestAppsSession.check()");

        // Assert: the page isn't theirs, so nothing is sent in their name.
        await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Someone else signed in.");
        await CheckAsync(page, "someone-else-signed-in", before);
        Assert.Equal(VisitStatus.Dispatched, await VisitStatusAsync(tenant, visitId));

        // Act: that session ends too, and the technician signs in.
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddMinutes(-31), "colleague");
        await page.Page.EvaluateAsync("() => window.crestAppsSession.check()");
        await SignInFromNoticeAsync(page);

        // Assert
        await Assertions.Expect(badge).ToContainTextAsync("Updated", new() { Timeout = 30_000 });
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        Assert.Equal(VisitStatus.EnRoute, await VisitStatusAsync(tenant, visitId));
        await page.ScreenshotAsync("session-ended-technician-signed-in");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task CompletingAnActivity_KeepsWhatThePersonTyped_AndSavesItAfterSigningIn(string viewportName)
    {
        // Arrange: a person writes their notes, and their session ends before they are done.
        const string Text = "They want a call back on Monday";
        var tenant = await CreateTenantAsync(OmnichannelConstants.Features.Managements);
        var activityId = await CreateActivityAsync(tenant);
        await using var page = await OpenAsync(tenant, viewportName);
        await page.GotoAsync($"Admin/omnichannel/activities/complete/{activityId}", LoadState.Load);
        var notes = page.Page.Locator("textarea[name$='Notes']");
        var complete = page.Page.Locator(".action-bar-bottom button[type='submit']");
        await notes.FillAsync(Text);
        var before = await FindingsAsync(page);
        await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddMinutes(-31));

        // Act
        await complete.ClickAsync();

        // Assert: nothing was sent, and the notes are still there.
        await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Your session ended.");
        await Assertions.Expect(notes).ToHaveValueAsync(Text);
        Assert.NotEqual(ActivityStatus.Completed, (await FindActivityAsync(tenant, activityId)).Status);
        await AssertCoversNothingAsync(page);
        await CheckAsync(page, "session-ended-complete-activity", before);

        // Act: they sign in on another tab, come back and complete it.
        await SignInFromNoticeAsync(page);
        await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();
        await complete.ClickAsync();
        await page.Page.WaitForURLAsync(url => !url.Contains("/complete/", StringComparison.OrdinalIgnoreCase), new() { Timeout = 60_000 });

        // Assert
        var activity = await FindActivityAsync(tenant, activityId);
        Assert.Equal(ActivityStatus.Completed, activity.Status);
        Assert.Equal(Text, activity.Notes);
    }

    [Fact]
    public async Task TypingAndClicking_KeepTheSession_WhichEndsOnceThePersonLeavesThePageAlone()
    {
        // Arrange
        var tenant = await CreateTenantAsync(OmnichannelConstants.Features.Managements, ContactCenterConstants.Feature.InboundVoice, TelephonyConstants.Feature.SoftPhone, TelephonyConstants.Feature.SoftPhoneExtension);
        var activityId = await CreateActivityAsync(tenant);
        await using var page = await OpenAsync(tenant, Viewport.Desktop.Name);

        foreach (var (path, selector, act) in new (string Path, string Selector, Func<ILocator, Task> Act)[]
        {
            ($"Admin/omnichannel/activities/complete/{activityId}", "textarea[name$='Notes']", field => field.PressSequentiallyAsync("a ")),
            ("softphone", "#telephony-soft-phone", phone => phone.ClickAsync(new() { Position = new() { X = 5, Y = 5 } })),
        })
        {
            await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow);
            await page.GotoAsync(path, LoadState.Load);
            var element = page.Page.Locator(selector);

            // Act: active for longer than the idle minute, without a request of the page's own.
            for (var second = 0; second < 90; second += 5)
            {
                await act(element);
                await page.Page.WaitForTimeoutAsync(5_000);
            }

            // Assert
            await page.Page.EvaluateAsync("() => window.crestAppsSession.check()");
            await Assertions.Expect(page.Page.Locator(Notice)).ToBeEmptyAsync();

            // Act: the person goes away, while the page asks for the phone's registration as it does on its own.
            await page.Page.EvaluateAsync("""
                url => setInterval(() => fetch(url, { headers: { 'X-Requested-With': 'XMLHttpRequest' } }).catch(() => { }), 5000)
                """, new Uri(tenant.BaseAddress, "Admin/contact-center/agent/soft-phone/registration-config").ToString());

            // Assert
            await Assertions.Expect(page.Page.Locator(Notice)).ToContainTextAsync("Your session ended.", new() { Timeout = 150_000 });
        }
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task EveryPageThatRefreshesItself_StopsWithTheSession_AndGoesOnAfterwards(string viewportName)
    {
        // Arrange
        var tenant = await CreateTenantAsync(
            ContactCenterConstants.Feature.InboundVoice,
            ContactCenterConstants.Feature.Supervision,
            TelephonyConstants.Feature.SoftPhone,
            TelephonyConstants.Feature.SoftPhoneExtension,
            MessagingConstants.Feature.Workspace,
            WorkforceContactCenterConstants.Features.Adherence,
            DispatchConstants.Features.Dispatch,
            TicketsConstants.Features.Tickets,
            BoardsConstants.Features.Boards);
        var boardId = await CreateBoardAsync(tenant);
        await using var page = await OpenAsync(tenant, viewportName);
        var failures = new List<string>();

        foreach (var (name, path) in new[]
        {
            ("supervisor-dashboard", "Admin/contact-center/dashboard"),
            ("agent-workspace", "Admin/contact-center/workspace"),
            ("soft-phone", "softphone"),
            ("messaging", "Admin/messaging"),
            ("adherence", "Admin/workforce/adherence"),
            ("dispatch-board", "Admin/dispatch/board"),
            ("board", $"Admin/board/{boardId}"),
        })
        {
            await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow);
            page.ClearProblems();
            var response = await page.GotoAsync(path, LoadState.Load);

            if (!response.Ok || await page.Page.Locator("[data-session-notice]").CountAsync() != 1)
            {
                failures.Add($"{name}: status {response.Status}, {await page.Page.Locator("[data-session-notice]").CountAsync()} notices");

                continue;
            }

            // The map of the dispatch board draws itself a moment later.
            await page.Page.WaitForTimeoutAsync(2_000);
            var before = await FindingsAsync(page);

            // Act: the session ends, and the person signs in again elsewhere.
            await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow.AddMinutes(-31));
            await page.Page.EvaluateAsync("() => window.crestAppsSession.check()");
            var ended = await page.Page.Locator(Notice).InnerTextAsync();
            await page.Page.WaitForTimeoutAsync(1_000);
            await page.ScreenshotAsync($"session-ended-{name}");

            // A full-page screenshot resizes the page for a moment, and the menu is read while it is still moving.
            await page.Page.WaitForTimeoutAsync(500);
            var findings = (await FindingsAsync(page)).Except(before, StringComparer.Ordinal).ToArray();

            await SetSessionAsync(page, tenant, DateTimeOffset.UtcNow);
            var resumed = await page.Page.Locator(Notice).InnerTextAsync();

            // As each time the person comes back to the page: a check that was already on its way knows the old session.
            for (var attempt = 0; attempt < 10 && resumed.Length > 0; attempt++)
            {
                await page.Page.EvaluateAsync("() => window.crestAppsSession.check()");
                resumed = await page.Page.Locator(Notice).InnerTextAsync();
            }

            await page.Page.WaitForTimeoutAsync(1_000);

            // Assert
            if (!ended.Contains("Your session ended.", StringComparison.Ordinal) || resumed.Length > 0)
            {
                failures.Add($"{name}: the notice said '{ended}' and afterwards '{resumed}'");
            }

            failures.AddRange(findings.Concat(page.Problems.Where(problem => problem.StartsWith("script:", StringComparison.Ordinal))).Select(problem => $"{name}: {problem}"));
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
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
    private async Task SetSessionAsync(SitePage page, TestTenant tenant, DateTimeOffset lastSeen, string userName = TestSiteLogin.UserName)
    {
        var (name, cookies) = await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateSessionCookieAsync(services, userName, lastSeen.AddMinutes(-5), lastSeen));

        // The site takes the cookie of an ended session away, so where it belongs is read from the first one.
        _issued ??= (await page.Context.CookiesAsync()).First(cookie => cookie.Name.StartsWith(name, StringComparison.Ordinal));

        foreach (var cookie in (await page.Context.CookiesAsync()).Where(cookie => cookie.Name.StartsWith(name, StringComparison.Ordinal)))
        {
            await page.Context.ClearCookiesAsync(new() { Name = cookie.Name });
        }

        await page.Context.AddCookiesAsync(cookies.Select(cookie => cookie.Split('=', 2)).Select(parts => new Cookie
        {
            Name = parts[0],
            Value = parts[1],
            Domain = _issued.Domain,
            Path = _issued.Path,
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
                const focused = document.activeElement;
                const field = focused !== document.body && !region.contains(focused) ? covers(focused) : '';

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

        // A full-page screenshot resizes a narrow page for a moment, and a color still changing back is read half way.
        await page.Page.WaitForTimeoutAsync(500);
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

    // Makes the administrator an available agent of a new queue.
    private Task<string> SignInToQueueAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var queues = services.GetRequiredService<IActivityQueueManager>();
            var queue = await queues.NewAsync(cancellationToken: cancellationToken);
            queue.Name = "Support";
            await queues.CreateAsync(queue, cancellationToken);

            var userId = await FindUserIdAsync(services);
            var agents = services.GetRequiredService<IAgentProfileManager>();
            var agent = await agents.FindByUserIdAsync(userId, cancellationToken);

            if (agent is null)
            {
                agent = await agents.NewAsync(cancellationToken: cancellationToken);
                agent.UserId = userId;
                agent.Name = userId;
                agent.AllowedQueueIds = [queue.ItemId];
                await agents.CreateAsync(agent, cancellationToken);
            }
            else
            {
                agent.AllowedQueueIds = [queue.ItemId];
                await agents.UpdateAsync(agent, cancellationToken: cancellationToken);
            }

            await services.GetRequiredService<IAgentPresenceManager>().SignInAsync(userId, [queue.ItemId], [], cancellationToken);

            return queue.ItemId;
        });

    private Task<AgentProfile> FindAgentAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
            await services.GetRequiredService<IAgentProfileManager>().FindByUserIdAsync(await FindUserIdAsync(services), TestContext.Current.CancellationToken));

    private static async Task<string> FindUserIdAsync(IServiceProvider services)
    {
        var users = services.GetRequiredService<UserManager<IUser>>();

        return await users.GetUserIdAsync(await users.FindByNameAsync(TestSiteLogin.UserName));
    }

    // A call the administrator has been on for a few minutes.
    private async Task<string> CreateCallAsync(TestTenant tenant)
    {
        var callId = Guid.NewGuid().ToString("N");
        TestPhoneProvider.SetState(callId, CallState.Connected);

        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var sites = services.GetRequiredService<ISiteService>();
            var settings = await sites.LoadSiteSettingsAsync();
            settings.Put(new TelephonySettings { DefaultProviderName = TestPhoneProvider.ProviderName });
            await sites.UpdateSiteSettingsAsync(settings);

            await services.GetRequiredService<ITelephonyInteractionStore>().CreateAsync(new TelephonyInteraction
            {
                InteractionId = callId,
                CallId = callId,
                ProviderName = TestPhoneProvider.ProviderName,
                UserId = await FindUserIdAsync(services),
                From = "+17025550101",
                To = "+17025550100",
                Direction = CallDirection.Inbound,
                Outcome = CallOutcome.InProgress,
                StartedUtc = DateTime.UtcNow.AddMinutes(-3),
                AnsweredUtc = DateTime.UtcNow.AddMinutes(-3),
            }, TestContext.Current.CancellationToken);
        });

        return callId;
    }

    private Task<string> CreateChatProfileAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var profiles = services.GetRequiredService<IAIProfileManager>();
            var profile = await profiles.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            profile.Name = "assistant";
            profile.DisplayText = "Assistant";
            profile.Type = AIProfileType.Chat;
            await profiles.CreateAsync(profile, TestContext.Current.CancellationToken);

            return profile.ItemId;
        });

    private Task<string> CreateActivityAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var activities = services.GetRequiredService<IOmnichannelActivityManager>();
            var activity = await activities.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            activity.AssignedToId = await users.GetUserIdAsync(await users.FindByNameAsync(TestSiteLogin.UserName));
            activity.AssignedToUsername = TestSiteLogin.UserName;
            activity.ScheduledUtc = DateTime.UtcNow;
            await activities.CreateAsync(activity, TestContext.Current.CancellationToken);

            return activity.ItemId;
        });

    private Task<OmnichannelActivity> FindActivityAsync(TestTenant tenant, string activityId)
        => _site.Host.InTenantAsync(tenant.Name, async services => await services.GetRequiredService<IOmnichannelActivityManager>().FindByIdAsync(activityId, TestContext.Current.CancellationToken));

    private Task<string> CreateBoardAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var boards = services.GetRequiredService<ICatalogManager<Board>>();
            var statuses = await services.GetRequiredService<IBoardService>().GetSource(TicketsConstants.RecordKind).GetStatusesAsync(TestContext.Current.CancellationToken);
            var board = await boards.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            board.Name = "Open work";
            board.Source = TicketsConstants.RecordKind;
            board.Columns = [new BoardColumn { Name = "New", StatusIds = [statuses[0].Id] }];
            await boards.CreateAsync(board, TestContext.Current.CancellationToken);

            return board.ItemId;
        });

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
