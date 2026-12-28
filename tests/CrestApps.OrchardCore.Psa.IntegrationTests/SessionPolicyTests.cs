using System.Net;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Workforce.ContactCenter;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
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
            "/Admin/contact-center/dashboard/state",
            "/Admin/contact-center/dashboard/dispatch",
            "/Admin/contact-center/dashboard/dialer",
            "/Admin/contact-center/shared-voicemail/count",
            "/Admin/workforce/adherence/rows",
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
        var (cookieName, cookies) = await _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var issued = issuedUtc ?? lastSeen ?? DateTimeOffset.UtcNow;
            var properties = new AuthenticationProperties
            {
                IssuedUtc = issued,
                ExpiresUtc = issued.AddDays(14),
            };

            if (signedIn is { } signedInUtc)
            {
                properties.Items[".crestapps.signedIn"] = signedInUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            }

            if (lastSeen is { } lastSeenUtc)
            {
                properties.Items[".crestapps.lastSeen"] = lastSeenUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            }

            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, properties, IdentityConstants.ApplicationScheme));

            // The cookie manager splits a large cookie into chunks, as the site would write it.
            var context = new DefaultHttpContext();
            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return (options.Cookie.Name, context.Response.Headers.SetCookie
                .Select(header => header.Split(';', 2)[0])
                .ToList());
        });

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
