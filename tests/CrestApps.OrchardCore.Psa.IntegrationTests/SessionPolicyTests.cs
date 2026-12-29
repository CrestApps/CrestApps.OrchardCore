using System.Net;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Hubs;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.SignalR.Core;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Workforce.ContactCenter;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The session and sign-in policy the Psa recipe turns on: 30 minutes idle, 12 hours at most, the password and lockout
/// rules, and Orchard Core's own two-factor sign-in for the recipe's privileged roles (Orchard Core's
/// <see cref="RoleLoginSettings"/>, not a rule of the session policy). Each sign-in test signs in over HTTP with a
/// sign-in cookie made for the case.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed partial class SessionPolicyTests
{
    private const string AgentRole = "Service Desk Agent";
    private const string FinanceRole = "Finance";

    private readonly PsaTestHost _host;

    public SessionPolicyTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Idle31Minutes_RequiresSignIn()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "pat", AgentRole);
        var now = DateTimeOffset.UtcNow;

        // Act
        var active = await GetAdminAsync(tenant, "pat", now.AddMinutes(-40), now.AddMinutes(-5));
        var idle = await GetAdminAsync(tenant, "pat", now.AddMinutes(-40), now.AddMinutes(-31));

        // Assert
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        AssertSignIn(idle);
    }

    [Fact]
    public async Task AnOpenBoard_AsksForItsCards_WithoutKeepingAnIdleSessionAlive()
    {
        // Arrange: the board page, opened by someone last active 20 minutes ago, and what its script asks for on its own.
        var tenant = await _host.CreateTenantAsync(OrchardCoreFeatureIds.SignalR);
        var boardId = await CreateBoardAsync(tenant);
        var now = DateTimeOffset.UtcNow;
        var signedIn = now.AddMinutes(-60);

        // Act
        using var page = await SendAsync(tenant, HttpMethod.Get, $"/Admin/board/{boardId}", signedIn, now.AddMinutes(-20));
        var html = await page.Response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var dataUrl = ReadAttribute(html, "data-data-url");
        var negotiateUrl = $"{ReadAttribute(html, "data-hub-url")}/negotiate?negotiateVersion=1";

        using var cards = await SendAsync(tenant, HttpMethod.Get, dataUrl, signedIn, now.AddMinutes(-20));
        using var connection = await SendAsync(tenant, HttpMethod.Post, negotiateUrl, signedIn, now.AddMinutes(-20));
        using var lateCards = await SendAsync(tenant, HttpMethod.Get, dataUrl, signedIn, now.AddMinutes(-31));
        using var latePage = await SendAsync(tenant, HttpMethod.Get, $"/Admin/board/{boardId}", signedIn, now.AddMinutes(-31));

        // Assert: opening the page counts as activity; the script's requests are answered but don't.
        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        Assert.True(page.CountsAsActivity);
        Assert.Equal(HttpStatusCode.OK, cards.Response.StatusCode);
        Assert.False(cards.CountsAsActivity);
        Assert.Equal(HttpStatusCode.OK, connection.Response.StatusCode);
        Assert.False(connection.CountsAsActivity);

        // So 31 minutes after the person's last activity the session has ended, however often the board asked.
        AssertSignIn(lateCards.Response);
        AssertSignIn(latePage.Response);
    }

    [Fact]
    public async Task WhatOpenPagesAskForOnTheirOwn_NeverCountsAsActivity()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(
            CalendarsConstants.Features.Reminders,
            TelephonyConstants.Feature.SoftPhone,
            DispatchConstants.Features.Mobile,
            MessagingConstants.Feature.Workspace,
            ContactCenterConstants.Feature.InboundVoice,
            ContactCenterConstants.Feature.Supervision,
            WorkforceContactCenterConstants.Features.Adherence);
        var now = DateTimeOffset.UtcNow;
        string[] paths =
        [
            "/Admin/api/calendars/reminders",
            "/Admin/dispatch/board/data",
            "/my-work/field/api/pack",
            "/my-work/field/api/token",
            "/Admin/messaging/attention",
            "/Admin/messaging/inbox",
            "/Admin/messaging/conversation/none/messages?afterTicks=0",
            "/Admin/contact-center/workspace/state",
            "/Admin/contact-center/agent/soft-phone/registration-config",
            "/Admin/contact-center/dashboard/state",
            "/Admin/contact-center/dashboard/dispatch",
            "/Admin/contact-center/dashboard/dialer",
            "/Admin/contact-center/shared-voicemail/count",
            "/Admin/workforce/adherence/rows",
            "/api/crestapps/session",
        ];

        // Act: the control is a page a person opens.
        using var page = await SendAsync(tenant, HttpMethod.Get, "/Admin/dispatch/board", now.AddMinutes(-60), now.AddMinutes(-20));
        var activity = new List<string>();

        foreach (var path in paths)
        {
            using var poll = await SendAsync(tenant, HttpMethod.Get, path, now.AddMinutes(-60), now.AddMinutes(-20));

            if (poll.CountsAsActivity)
            {
                activity.Add($"{path} ({(int)poll.Response.StatusCode})");
            }
        }

        // Assert: a path that no endpoint answers would count as activity too, so each of these is a real endpoint.
        Assert.True(page.CountsAsActivity);
        Assert.Empty(activity);
    }

    [Theory]
    [InlineData(HttpTransportType.WebSockets)]
    [InlineData(HttpTransportType.LongPolling)]
    public async Task ALiveConnection_ClosesWithItsSession_SoTheAgentIsNoLongerRouted(HttpTransportType transport)
    {
        // Arrange: two agents whose sessions run out in a few seconds, with the live connections their pages open. The
        // idle one has five, which all close at the same moment.
        var tenant = await _host.CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice);
        var idleId = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "idle", "Administrator"));
        var activeId = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "active", "Administrator"));
        var signedIn = DateTimeOffset.UtcNow.AddMinutes(-60);
        var lastSeen = DateTimeOffset.UtcNow.AddMinutes(-30).AddSeconds(25);

        await using var idle = await ConnectAgentAsync(tenant, "idle", signedIn, lastSeen, transport);
        await using var second = await ConnectAgentAsync(tenant, "idle", signedIn, lastSeen, transport);
        await using var third = await ConnectAgentAsync(tenant, "idle", signedIn, lastSeen, transport);
        await using var fourth = await ConnectAgentAsync(tenant, "idle", signedIn, lastSeen, transport);
        await using var fifth = await ConnectAgentAsync(tenant, "idle", signedIn, lastSeen, transport);
        var activeCookies = new CookieContainer();
        await using var active = await ConnectAgentAsync(tenant, "active", signedIn, lastSeen, transport, activeCookies);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        idle.Closed += _ =>
        {
            closed.TrySetResult();

            return Task.CompletedTask;
        };

        Assert.True(await IsOnlineAsync(tenant, idleId));
        Assert.True(await IsOnlineAsync(tenant, activeId));

        // Act: one agent opens a page, which counts as activity. The other only has a page open, whose check-ins don't.
        using var page = await SendAsync(tenant, HttpMethod.Get, "/Admin", signedIn, lastSeen, "active");

        // The browser sends the renewed cookie from then on, with every poll too.
        SetCookies(activeCookies, page.Response.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';', 2)[0]));

        await idle.InvokeAsync("Heartbeat", TestContext.Current.CancellationToken);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        // Assert: the agent whose session ended is offline to routing and can't connect again; the other goes on.
        Assert.True(page.CountsAsActivity);

        for (var attempt = 0; attempt < 50 && await IsOnlineAsync(tenant, idleId); attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.False(await IsOnlineAsync(tenant, idleId));
        await Assert.ThrowsAnyAsync<Exception>(() => idle.StartAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HubConnectionState.Connected, active.State);
        await active.InvokeAsync("Heartbeat", TestContext.Current.CancellationToken);
        Assert.True(await IsOnlineAsync(tenant, activeId));
    }

    [Fact]
    public async Task SigningOut_ClosesTheSessionsLiveConnections_AndNoOtherSessions()
    {
        // Arrange: one person signed in on two devices.
        var tenant = await _host.CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice);
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "agent", "Administrator"));
        var now = DateTimeOffset.UtcNow;
        await using var here = await ConnectAgentAsync(tenant, "agent", now.AddMinutes(-10), now, HttpTransportType.WebSockets);
        await using var elsewhere = await ConnectAgentAsync(tenant, "agent", now.AddMinutes(-20), now, HttpTransportType.WebSockets);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        here.Closed += _ =>
        {
            closed.TrySetResult();

            return Task.CompletedTask;
        };

        // Act: a request with a cookie the policy refuses signs the session out, as the 'Sign out' button does.
        using var refused = await SendAsync(tenant, HttpMethod.Get, "/Admin", now.AddMinutes(-10), now.AddMinutes(-31), "agent");
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // Assert
        AssertSignIn(refused.Response);
        Assert.Equal(HubConnectionState.Connected, elsewhere.State);
        await elsewhere.InvokeAsync("Heartbeat", TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AChangedPassword_ClosesTheSessionsLiveConnections()
    {
        // Arrange: a session with a live connection, whose cookie is old enough to have its security stamp checked.
        var tenant = await _host.CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice);
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "agent", "Administrator"));
        var now = DateTimeOffset.UtcNow;
        var signedIn = now.AddMinutes(-60);
        var (_, cookies) = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateSessionCookieAsync(services, "agent", signedIn, now, now.AddMinutes(-45)));
        await using var connection = await ConnectAgentAsync(tenant, "agent", signedIn, now, HttpTransportType.WebSockets);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        connection.Closed += _ =>
        {
            closed.TrySetResult();

            return Task.CompletedTask;
        };

        // Act: the password changes on another device, and the page asks for something.
        await _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var result = await users.UpdateSecurityStampAsync(await users.FindByNameAsync("agent"));

            Assert.True(result.Succeeded);
        });

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/{_host.GetSettings(tenant.Name).RequestUrlPrefix}/Admin");
        request.Headers.Add("Cookie", string.Join("; ", cookies));
        using var refused = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        AssertSignIn(refused);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AnIdleAgent_IsTakenOffline_AndKeepsTheirQueues_WhileSigningOutLeavesThem()
    {
        // Arrange: an available agent in a queue, whose page's session then ends.
        var tenant = await _host.CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice);
        var userId = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "agent", "Administrator"));
        var queueId = await SignInToQueueAsync(tenant, userId);
        var now = DateTimeOffset.UtcNow;
        await using var connection = await ConnectAgentAsync(tenant, "agent", now.AddMinutes(-10), now, HttpTransportType.WebSockets);

        // Act: idle, then found by the cleanup that runs each minute, once the agent wasn't heard from for a while.
        using var idle = await SendAsync(tenant, HttpMethod.Get, "/Admin", now.AddMinutes(-10), now.AddMinutes(-31), "agent");

        for (var attempt = 0; attempt < 50 && await IsOnlineAsync(tenant, userId); attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        var isOnline = await IsOnlineAsync(tenant, userId);
        var atTheEnd = await FindAgentAsync(tenant, userId);
        var revokedAtTheEnd = await CountRevokedAsync(tenant, userId);
        await ExpireAsync(tenant, userId);
        var later = await FindAgentAsync(tenant, userId);
        var revokedLater = await CountRevokedAsync(tenant, userId);

        // Assert: out of routing at once, offline with no phone credentials a little later, and still in the queue.
        AssertSignIn(idle.Response);
        Assert.False(isOnline);
        Assert.Equal([queueId], atTheEnd.QueueIds);
        Assert.Equal(0, revokedAtTheEnd);
        Assert.Equal(AgentPresenceStatus.Offline, later.PresenceStatus);
        Assert.Equal([queueId], later.QueueIds);
        Assert.Equal(1, revokedLater);

        // Act: the agent comes back and signs out by hand.
        await SignInToQueueAsync(tenant, userId, queueId);
        await _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = services };
            context.User = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await users.FindByNameAsync("agent"));
            await context.SignOutAsync(IdentityConstants.ApplicationScheme);
        });
        var signedOut = await FindAgentAsync(tenant, userId);

        // Assert
        Assert.Equal(AgentPresenceStatus.Offline, signedOut.PresenceStatus);
        Assert.Empty(signedOut.QueueIds);
        Assert.Equal(2, await CountRevokedAsync(tenant, userId));
    }

    [Fact]
    public async Task AnAgentOnACall_StaysSignedIn_UntilTheIdleTimeAfterIt_OrTheAbsoluteLimit()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice);
        var userId = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "agent", "Administrator"));
        var now = DateTimeOffset.UtcNow;
        var signedIn = now.AddMinutes(-90);

        async Task<bool> GoesOnAsync(string path, DateTimeOffset since)
        {
            using var response = await SendAsync(tenant, HttpMethod.Get, path, since, now.AddMinutes(-40), "agent");
            var body = await response.Response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            return response.Response.StatusCode == HttpStatusCode.OK && !body.Contains("\"signedIn\":false", StringComparison.Ordinal);
        }

        // Act: 40 minutes after the agent last did anything, during each of these calls.
        var withoutCall = await GoesOnAsync("/Admin", signedIn);
        var callId = await CreateCallAsync(tenant, userId, CallState.Connected);
        var onCall = await GoesOnAsync("/Admin", signedIn);
        var pollOnCall = await GoesOnAsync("/api/crestapps/session", signedIn);
        var tooLong = await GoesOnAsync("/Admin", now.AddHours(-13));
        TestPhoneProvider.SetState(callId, CallState.OnHold);
        var onHold = await GoesOnAsync("/Admin", signedIn);
        await SetCallAsync(tenant, callId, call => call.AwaitingAnswer = true);
        var ringing = await GoesOnAsync("/Admin", signedIn);
        await SetCallAsync(tenant, callId, call =>
        {
            call.AwaitingAnswer = false;
            call.Outcome = CallOutcome.Completed;
            call.EndedUtc = now.UtcDateTime.AddMinutes(-20);
        });
        var afterTheCall = await GoesOnAsync("/Admin", signedIn);
        await SetCallAsync(tenant, callId, call => call.EndedUtc = now.UtcDateTime.AddMinutes(-31));
        var longAfterTheCall = await GoesOnAsync("/Admin", signedIn);

        // A record that says the call goes on, of a call the provider doesn't know any more.
        await CreateCallAsync(tenant, userId, state: null);
        var stale = await GoesOnAsync("/Admin", signedIn);

        // Assert
        Assert.False(withoutCall);
        Assert.True(onCall);
        Assert.True(pollOnCall);
        Assert.False(tooLong);
        Assert.True(onHold);
        Assert.False(ringing);
        Assert.True(afterTheCall);
        Assert.False(longAfterTheCall);
        Assert.False(stale);
    }

    [Fact]
    public async Task ALiveConnection_StaysOpenDuringACall()
    {
        // Arrange: two agents whose sessions run out in a few seconds, one of them on a call.
        var tenant = await _host.CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice);
        var onCallId = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "talking", "Administrator"));
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "idle", "Administrator"));
        await CreateCallAsync(tenant, onCallId, CallState.Connected);
        var lastSeen = DateTimeOffset.UtcNow.AddMinutes(-30).AddSeconds(15);
        await using var onCall = await ConnectAgentAsync(tenant, "talking", lastSeen.AddMinutes(-10), lastSeen, HttpTransportType.WebSockets);
        await using var idle = await ConnectAgentAsync(tenant, "idle", lastSeen.AddMinutes(-10), lastSeen, HttpTransportType.WebSockets);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        idle.Closed += _ =>
        {
            closed.TrySetResult();

            return Task.CompletedTask;
        };

        // Act
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HubConnectionState.Connected, onCall.State);
        await onCall.InvokeAsync("Heartbeat", TestContext.Current.CancellationToken);
        Assert.True(await IsOnlineAsync(tenant, onCallId));
    }

    [Fact]
    public async Task AnOpenPage_LearnsWhetherItsSessionEnded_AndReportsWhatThePersonDid()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ContactCenterConstants.Feature.InboundVoice);
        var now = DateTimeOffset.UtcNow;

        // Act
        using var goesOn = await SendAsync(tenant, HttpMethod.Get, "/api/crestapps/session", now.AddMinutes(-60), now.AddMinutes(-20));
        using var ended = await SendAsync(tenant, HttpMethod.Get, "/api/crestapps/session", now.AddMinutes(-60), now.AddMinutes(-31));
        using var typed = await SendAsync(tenant, HttpMethod.Post, "/api/crestapps/session/activity", now.AddMinutes(-60), now.AddMinutes(-20));
        var active = await goesOn.Response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var over = await ended.Response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert: asking about the session doesn't keep it open; what the person typed does.
        Assert.Contains("\"signedIn\":true", active, StringComparison.Ordinal);
        Assert.Contains("\"signedIn\":false", over, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, ended.Response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, typed.Response.StatusCode);
        Assert.True(typed.CountsAsActivity);
    }

    [Fact]
    public async Task TheTestTenant_RefusesAShortPassword_AndLocksAnAccountAfterRepeatedFailedSignIns()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();

        // Act: Identity's rules on the tenant, and a new user with a nine-character password that meets the rest.
        var (password, lockout, refused, lockedAfterFive, lockedAfterSix) = await _host.InTenantAsync(tenant, async services =>
        {
            var options = services.GetRequiredService<IOptions<IdentityOptions>>().Value;
            var users = services.GetRequiredService<UserManager<IUser>>();
            var result = await users.CreateAsync(new User { UserName = "shorty", Email = "shorty@example.com", EmailConfirmed = true }, "Passw0rd!");

            // Wrong passwords counted as the sign-in page counts them. Orchard Core's user store returns the count from
            // before its increment, so Identity locks the account on the failure after MaxFailedAccessAttempts.
            var user = new User { UserName = "locky", Email = "locky@example.com", EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, TestSiteLogin.Password)).Succeeded);

            for (var attempt = 0; attempt < 5; attempt++)
            {
                await users.AccessFailedAsync(user);
            }

            var afterFive = await users.IsLockedOutAsync(user);
            await users.AccessFailedAsync(user);

            return (options.Password, options.Lockout, result.Errors.Select(error => error.Code).ToArray(), afterFive, await users.IsLockedOutAsync(user));
        });

        // Assert
        Assert.Equal(10, password.RequiredLength);
        Assert.Equal(4, password.RequiredUniqueChars);
        Assert.Contains(nameof(IdentityErrorDescriber.PasswordTooShort), refused);
        Assert.Equal(5, lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), lockout.DefaultLockoutTimeSpan);
        Assert.True(lockout.AllowedForNewUsers);
        Assert.False(lockedAfterFive);
        Assert.True(lockedAfterSix);
    }

    [Fact]
    public async Task IssuedThirteenHoursAgo_RequiresSignIn()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "pat", AgentRole);
        var now = DateTimeOffset.UtcNow;

        // Act
        var elevenHours = await GetAdminAsync(tenant, "pat", now.AddHours(-11), now.AddMinutes(-1));
        var thirteenHours = await GetAdminAsync(tenant, "pat", now.AddHours(-13), now.AddMinutes(-1));

        // A cookie issued before the policy was on, without its stamps, counts from when it was issued.
        var unstamped = await GetAdminAsync(tenant, "pat", null, null, issuedUtc: now.AddHours(-13));

        // Assert
        Assert.Equal(HttpStatusCode.OK, elevenHours.StatusCode);
        AssertSignIn(thirteenHours);
        AssertSignIn(unstamped);
    }

    [Fact]
    public async Task TheTestTenant_RequiresTwoFactorOfItsPrivilegedRoles_WithOrchardCoresRoleSetting()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "fran", FinanceRole);
        await CreateUserAsync(tenant, "pat", AgentRole);

        // Act
        var settings = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ISiteService>().GetSettingsAsync<RoleLoginSettings>());
        var finance = await IsTwoFactorRequiredAsync(tenant, "fran");
        var agent = await IsTwoFactorRequiredAsync(tenant, "pat");
        var administrator = await IsTwoFactorRequiredAsync(tenant, TestSiteLogin.UserName);

        // Assert: the recipe's roles that see finance, security or every account's data; the site's administrator is
        // left out so a new site can be signed in to with a password.
        Assert.True(settings.RequireTwoFactorAuthenticationForSpecificRoles);
        Assert.Equal(
            ["Account Manager", "Dispatcher", "Executive", FinanceRole, "Portal Administrator", "Project Manager", "PSA Administrator", "Resource Manager", "Security Administrator", "Service Manager"],
            settings.Roles.Order(StringComparer.OrdinalIgnoreCase));
        Assert.True(finance);
        Assert.False(agent);
        Assert.False(administrator);
    }

    [Fact]
    public async Task RequiredRoleMemberWithout2fa_RedirectedToEnrolment()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "fran", FinanceRole);
        await CreateUserAsync(tenant, "pat", AgentRole);
        var now = DateTimeOffset.UtcNow;

        // Act
        var finance = await GetAdminAsync(tenant, "fran", now.AddMinutes(-2), now.AddMinutes(-1));
        var agent = await GetAdminAsync(tenant, "pat", now.AddMinutes(-2), now.AddMinutes(-1));

        // Assert: Orchard Core sends a member of a required role without a second factor to set one up.
        var securityPath = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IOptions<global::OrchardCore.Users.UserOptions>>().Value.SecurityPath));

        Assert.Equal(HttpStatusCode.Redirect, finance.StatusCode);
        Assert.EndsWith("/" + securityPath, finance.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, agent.StatusCode);
    }

    private async Task<HubConnection> ConnectAgentAsync(TestTenant tenant, string userName, DateTimeOffset signedIn, DateTimeOffset lastSeen, HttpTransportType transport, CookieContainer jar = null)
    {
        jar ??= new CookieContainer();
        var (_, cookies) = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateSessionCookieAsync(services, userName, signedIn, lastSeen));
        SetCookies(jar, cookies);

        var address = new Uri(_host.BaseAddress, _host.GetSettings(tenant.Name).RequestUrlPrefix + SignalRHubRoutes.GetHubPath<ContactCenterHub>());
        var connection = new HubConnectionBuilder()
            .WithUrl(address, options =>
            {
                options.Transports = transport;
                options.Cookies = jar;
            })
            .Build();

        await connection.StartAsync(TestContext.Current.CancellationToken);

        // Answered only once the hub finished registering the connection.
        await connection.InvokeAsync("Heartbeat", TestContext.Current.CancellationToken);

        return connection;
    }

    private void SetCookies(CookieContainer jar, IEnumerable<string> cookies)
    {
        foreach (var cookie in cookies)
        {
            var parts = cookie.Split('=', 2);

            jar.Add(new Cookie(parts[0], parts[1], "/", _host.BaseAddress.Host));
        }
    }

    // Makes the user an available agent of a queue, a new one unless its identifier is given.
    private Task<string> SignInToQueueAsync(TestTenant tenant, string userId, string queueId = null)
        => _host.InTenantAsync(tenant, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;

            if (queueId is null)
            {
                var queues = services.GetRequiredService<IActivityQueueManager>();
                var queue = await queues.NewAsync(cancellationToken: cancellationToken);
                queue.Name = "Support";
                await queues.CreateAsync(queue, cancellationToken);
                queueId = queue.ItemId;

                var agents = services.GetRequiredService<IAgentProfileManager>();
                var agent = await agents.NewAsync(cancellationToken: cancellationToken);
                agent.UserId = userId;
                agent.Name = userId;
                agent.AllowedQueueIds = [queueId];
                await agents.CreateAsync(agent, cancellationToken);
            }

            var presence = services.GetRequiredService<IAgentPresenceManager>();
            await presence.SignInAsync(userId, [queueId], [], cancellationToken);

            return queueId;
        });

    private Task<AgentProfile> FindAgentAsync(TestTenant tenant, string userId)
        => _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAgentProfileManager>().FindByUserIdAsync(userId, TestContext.Current.CancellationToken));

    // A call the user has been on for an hour. Without a state, the provider doesn't know it.
    private async Task<string> CreateCallAsync(TestTenant tenant, string userId, CallState? state)
    {
        var callId = Guid.NewGuid().ToString("N");

        if (state is { } known)
        {
            TestPhoneProvider.SetState(callId, known);
        }

        await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITelephonyInteractionStore>().CreateAsync(new TelephonyInteraction
        {
            InteractionId = callId,
            CallId = callId,
            ProviderName = TestPhoneProvider.ProviderName,
            UserId = userId,
            Direction = CallDirection.Inbound,
            Outcome = CallOutcome.InProgress,
            StartedUtc = DateTime.UtcNow.AddHours(-1),
            AnsweredUtc = DateTime.UtcNow.AddHours(-1),
        }, TestContext.Current.CancellationToken));

        return callId;
    }

    private Task SetCallAsync(TestTenant tenant, string callId, Action<TelephonyInteraction> change)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<ITelephonyInteractionStore>().UpdateByIdAsync(callId, call =>
        {
            change(call);

            return true;
        }, TestContext.Current.CancellationToken));

    private Task<int> CountRevokedAsync(TestTenant tenant, string userId)
        => _host.InTenantAsync(tenant, services => Task.FromResult(services.GetServices<ISoftPhoneCredentialRevoker>().OfType<RecordingCredentialRevoker>().Single().UserIds.Count(id => id == userId)));

    // As the background cleanup does, two minutes after the agent was last heard from.
    private async Task ExpireAsync(TestTenant tenant, string userId)
    {
        await _host.InTenantAsync(tenant, async services =>
        {
            var sessions = services.GetRequiredService<IAgentSessionManager>();
            var session = await sessions.FindByUserIdAsync(userId, TestContext.Current.CancellationToken);
            session.LastHeartbeatUtc = DateTime.UtcNow.AddMinutes(-2);
            await sessions.UpdateAsync(session, cancellationToken: TestContext.Current.CancellationToken);
        });

        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgentSessionService>().ExpireStaleAsync(TestContext.Current.CancellationToken));
    }

    private Task<bool> IsOnlineAsync(TestTenant tenant, string userId)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAgentSessionService>().BuildSnapshotAsync(userId, TestContext.Current.CancellationToken)).IsOnline);

    private static void AssertSignIn(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("Login", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private Task CreateUserAsync(TestTenant tenant, string userName, string role)
        => _host.InTenantAsync(tenant, async services =>
        {
            var user = new User
            {
                UserName = userName,
                Email = $"{userName}@example.com",
                EmailConfirmed = true,
                IsEnabled = true,
                RoleNames = [role],
            };

            var result = await services.GetRequiredService<UserManager<IUser>>().CreateAsync(user, TestSiteLogin.Password);

            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        });

    private Task<bool> IsTwoFactorRequiredAsync(TestTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);

            return await services.GetRequiredService<ITwoFactorAuthenticationHandlerCoordinator>().IsRequiredAsync(user);
        });

    private Task<string> CreateBoardAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var boards = services.GetRequiredService<ICatalogManager<Board>>();
            var statuses = await services.GetRequiredService<IBoardService>().GetSource(TicketsConstants.RecordKind).GetStatusesAsync(TestContext.Current.CancellationToken);
            var board = await boards.NewAsync();

            board.Name = "Open work";
            board.Source = TicketsConstants.RecordKind;
            board.Columns = [new BoardColumn { Name = "New", StatusIds = [statuses[0].Id] }];
            await boards.CreateAsync(board);

            return board.ItemId;
        });

    private static string ReadAttribute(string html, string name)
    {
        var value = AttributeValue().Matches(html).FirstOrDefault(match => match.Groups["name"].Value == name)?.Groups["value"].Value;

        Assert.False(string.IsNullOrEmpty(value), $"The page has no {name}.");

        return WebUtility.HtmlDecode(value);
    }

    // Signs in as the user with a cookie stamped as the session policy stamps it, and asks for the admin dashboard.
    private async Task<HttpResponseMessage> GetAdminAsync(TestTenant tenant, string userName, DateTimeOffset? signedIn, DateTimeOffset? lastSeen, DateTimeOffset? issuedUtc = null)
        => (await SendAsync(tenant, HttpMethod.Get, "/Admin", signedIn, lastSeen, userName, issuedUtc)).Response;

    // Sends a request as the site's administrator, or another user, with a cookie stamped as the session policy stamps it.
    private async Task<SessionResponse> SendAsync(
        TestTenant tenant,
        HttpMethod method,
        string path,
        DateTimeOffset? signedIn,
        DateTimeOffset? lastSeen,
        string userName = TestSiteLogin.UserName,
        DateTimeOffset? issuedUtc = null)
    {
        var settings = _host.GetSettings(tenant.Name);
        var (cookieName, cookies) = await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateSessionCookieAsync(services, userName, signedIn, lastSeen, issuedUtc));

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(method, path.StartsWith($"/{settings.RequestUrlPrefix}/", StringComparison.OrdinalIgnoreCase) ? path : $"/{settings.RequestUrlPrefix}{path}");

        request.Headers.Add("Cookie", string.Join("; ", cookies));

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // The policy writes the cookie again when it records the request as the session's last use.
        var countsAsActivity = response.Headers.TryGetValues("Set-Cookie", out var written)
            && written.Any(header => header.StartsWith(cookieName, StringComparison.Ordinal) && !header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

        return new SessionResponse(response, countsAsActivity);
    }

    private sealed record SessionResponse(HttpResponseMessage Response, bool CountsAsActivity) : IDisposable
    {
        public void Dispose() => Response.Dispose();
    }

    [GeneratedRegex("(?<name>data-[a-z-]+)=\"(?<value>[^\"]*)\"")]
    private static partial Regex AttributeValue();
}
