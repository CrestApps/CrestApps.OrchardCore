using System.Net;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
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
public sealed class SessionPolicyTests
{
    private const string AgentRole = "Service Desk Agent";
    private const string FinanceRole = "Finance";
    private const string PortalUserRole = "Portal User";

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
    public async Task ThePsaTenant_RefusesAShortPassword_AndLocksAnAccountAfterRepeatedFailedSignIns()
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
            Assert.True((await users.CreateAsync(user, PsaTestHost.AdminPassword)).Succeeded);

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
    public async Task ThePsaTenant_RequiresTwoFactorOfItsPrivilegedRoles_WithOrchardCoresRoleSetting()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "fran", FinanceRole);
        await CreateUserAsync(tenant, "pat", AgentRole);

        // Act
        var settings = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ISiteService>().GetSettingsAsync<RoleLoginSettings>());
        var finance = await IsTwoFactorRequiredAsync(tenant, "fran");
        var agent = await IsTwoFactorRequiredAsync(tenant, "pat");
        var administrator = await IsTwoFactorRequiredAsync(tenant, PsaTestHost.AdminUserName);

        // Assert: the recipe's roles that see finance, security or every account's data; the site's administrator is
        // left out so a new site can be signed in to with a password.
        Assert.True(settings.RequireTwoFactorAuthenticationForSpecificRoles);
        Assert.Equal(
            ["Account Manager", "Dispatcher", "Executive", FinanceRole, "Portal Administrator", "PSA Administrator", "Service Manager"],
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

    [Fact]
    public async Task PortalUserOfFlaggedAccount_Requires2fa()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "casey", PortalUserRole);
        await CreateAccountAsync(tenant, "Contoso", "casey", requireTwoFactor: true);

        // Act
        var required = await IsTwoFactorRequiredAsync(tenant, "casey");

        // Assert
        Assert.True(required);
    }

    [Fact]
    public async Task PortalUserOfUnflaggedAccount_NotRequired()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "casey", PortalUserRole);
        await CreateAccountAsync(tenant, "Contoso", "casey", requireTwoFactor: false);

        // Act
        var required = await IsTwoFactorRequiredAsync(tenant, "casey");

        // Assert
        Assert.False(required);
    }

    private static void AssertSignIn(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("Login", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private Task CreateUserAsync(PsaTenant tenant, string userName, string role)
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

            var result = await services.GetRequiredService<UserManager<IUser>>().CreateAsync(user, PsaTestHost.AdminPassword);

            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        });

    private async Task CreateAccountAsync(PsaTenant tenant, string name, string memberUserName, bool requireTwoFactor)
        => await _host.InTenantAsync(tenant, async services =>
        {
            var user = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(memberUserName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = name;
            account.Alter<AccountMembersPart>(part =>
            {
                part.RequireTwoFactor = requireTwoFactor;
                part.Members = [new AccountMember { UserId = user.UserId, UserName = user.UserName, Email = user.Email, Role = AccountMemberRole.Member }];
            });

            await contentManager.CreateAsync(account, VersionOptions.Published);
        });

    private Task<bool> IsTwoFactorRequiredAsync(PsaTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);

            return await services.GetRequiredService<ITwoFactorAuthenticationHandlerCoordinator>().IsRequiredAsync(user);
        });

    // Signs in as the user with a cookie stamped as the session policy stamps it, and asks for the admin dashboard.
    private async Task<HttpResponseMessage> GetAdminAsync(PsaTenant tenant, string userName, DateTimeOffset? signedIn, DateTimeOffset? lastSeen, DateTimeOffset? issuedUtc = null)
    {
        var settings = _host.GetSettings(tenant.Name);
        var cookies = await _host.InTenantAsync(tenant, async services =>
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

            return context.Response.Headers.SetCookie
                .Select(header => header.Split(';', 2)[0])
                .ToList();
        });

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.RequestUrlPrefix}/Admin");

        request.Headers.Add("Cookie", string.Join("; ", cookies));

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
