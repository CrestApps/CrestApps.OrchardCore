using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Psa;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.RateLimits;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The security of the people who manage a customer account, and of the pages around them, on a PSA tenant: an account
/// admin is put in the recipe's Portal Administrator role, so Orchard Core's two-factor setting reaches them; the members
/// page changes roles and removes members through the same service; a presence check-in does not keep an idle session
/// open; quoting does not open every customer's invoices; and inviting is rate limited.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed partial class PortalAdministratorSecurityTests
{
    private const string AgentRole = "Service Desk Agent";

    private readonly PsaTestHost _host;

    public PortalAdministratorSecurityTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task AnAccountAdmin_IsRequiredToUseTwoFactor_AndAMemberIsNot()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "ada");
        await CreateUserAsync(tenant, "bob");

        // Act: an account is saved with an admin and a member, as a recipe, an import or the editor saves it.
        var accountId = await CreateAccountAsync(tenant, "Contoso", ("ada", AccountMemberRole.Admin), ("bob", AccountMemberRole.Member));

        // Assert
        Assert.True(await IsTwoFactorRequiredAsync(tenant, "ada"));
        Assert.True(await IsInRoleAsync(tenant, "ada", PsaConstants.Roles.PortalAdministrator));
        Assert.False(await IsTwoFactorRequiredAsync(tenant, "bob"));
        Assert.False(await IsInRoleAsync(tenant, "bob", PsaConstants.Roles.PortalAdministrator));

        // Act: the account is saved again with ada as a plain member, and then removed.
        await SaveMembersAsync(tenant, accountId, ("ada", AccountMemberRole.Member), ("bob", AccountMemberRole.Admin));
        var adaAfterDemotion = await IsTwoFactorRequiredAsync(tenant, "ada");
        var bobAfterPromotion = await IsTwoFactorRequiredAsync(tenant, "bob");

        await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            await contentManager.RemoveAsync(await contentManager.GetAsync(accountId, VersionOptions.Latest));
        });

        // Assert: the role follows the admin; nobody keeps it once no account makes them an admin.
        Assert.False(adaAfterDemotion);
        Assert.True(bobAfterPromotion);
        Assert.False(await IsInRoleAsync(tenant, "bob", PsaConstants.Roles.PortalAdministrator));
        Assert.False(await IsTwoFactorRequiredAsync(tenant, "bob"));
    }

    [Fact]
    public async Task AnAccountAdmin_WhoseRoleWasTakenAwayOnTheUserEditor_GetsItBack()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "ada");
        await CreateAccountAsync(tenant, "Contoso", ("ada", AccountMemberRole.Admin));

        // Act: the role is taken off and the user saved, as the user editor does.
        await _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var user = await users.FindByNameAsync("ada");

            ((User)user).RoleNames.Remove(PsaConstants.Roles.PortalAdministrator);
            await users.UpdateAsync(user);
        });

        // Assert
        Assert.True(await IsInRoleAsync(tenant, "ada", PsaConstants.Roles.PortalAdministrator));
    }

    [Fact]
    public async Task TheMembersPage_ChangesARole_AndRemovesAMember_AndKeepsAnAdmin()
    {
        // Arrange: ada administers the account (with a second factor, as the tenant requires of her); bob is a member.
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "ada", twoFactor: true);
        await CreateUserAsync(tenant, "bob");
        var accountId = await CreateAccountAsync(tenant, "Contoso", ("ada", AccountMemberRole.Admin), ("bob", AccountMemberRole.Member));
        var bobId = await UserIdAsync(tenant, "bob");
        var adaId = await UserIdAsync(tenant, "ada");

        // Act: ada makes bob an admin.
        var promoted = await PostMembersPageAsync(tenant, "ada", $"account/members/{bobId}/role", new() { ["role"] = nameof(AccountMemberRole.Admin) });
        var bobPromoted = await MemberRoleAsync(tenant, accountId, bobId);
        var bobInRole = await IsInRoleAsync(tenant, "bob", PsaConstants.Roles.PortalAdministrator);

        // Act: ada removes bob, then tries to step down while she is the only admin left.
        var removed = await PostMembersPageAsync(tenant, "ada", $"account/members/{bobId}/remove", []);
        var lastAdmin = await PostMembersPageAsync(tenant, "ada", $"account/members/{adaId}/role", new() { ["role"] = nameof(AccountMemberRole.Member) });

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, promoted);
        Assert.Equal(AccountMemberRole.Admin, bobPromoted);
        Assert.True(bobInRole);
        Assert.Equal(HttpStatusCode.Redirect, removed);
        Assert.Null(await MemberRoleAsync(tenant, accountId, bobId));
        Assert.False(await IsInRoleAsync(tenant, "bob", PsaConstants.Roles.PortalAdministrator));
        Assert.Equal(HttpStatusCode.Redirect, lastAdmin);
        Assert.Equal(AccountMemberRole.Admin, await MemberRoleAsync(tenant, accountId, adaId));
    }

    [Fact]
    public async Task TheMembersPage_RefusesAMemberWhoIsNotAnAdmin()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "ada", twoFactor: true);
        await CreateUserAsync(tenant, "bob");
        var accountId = await CreateAccountAsync(tenant, "Contoso", ("ada", AccountMemberRole.Admin), ("bob", AccountMemberRole.Member));
        var adaId = await UserIdAsync(tenant, "ada");

        // Act
        var status = await PostMembersPageAsync(tenant, "bob", $"account/members/{adaId}/remove", [], tokenPage: "ChangePassword");

        // Assert: refused (the cookie sign-in sends a refusal to the access denied page).
        Assert.True(status is HttpStatusCode.Forbidden or HttpStatusCode.Redirect, $"The members page answered {status}.");
        Assert.Equal(AccountMemberRole.Admin, await MemberRoleAsync(tenant, accountId, adaId));
    }

    [Fact]
    public async Task APresenceCheckIn_IsNotActivity_SoItNeverKeepsAnIdleSessionOpen()
    {
        // Arrange: an agent last did something five minutes ago, so a request of theirs is recorded as their activity.
        var tenant = await _host.CreateTenantAsync();
        await CreateUserAsync(tenant, "pat", role: AgentRole);
        var now = DateTimeOffset.UtcNow;

        // Act
        var page = await SendWithSessionAsync(tenant, "pat", HttpMethod.Get, "Admin", now.AddMinutes(-40), now.AddMinutes(-5));
        var presence = await SendWithSessionAsync(tenant, "pat", HttpMethod.Post, "Admin/ticket/any-ticket/presence", now.AddMinutes(-40), now.AddMinutes(-5));

        // Assert: the page renews the sign-in cookie with the new last activity; the check-in leaves it as it was.
        Assert.True(page.RenewedCookie);
        Assert.False(presence.RenewedCookie);
        Assert.NotEqual(HttpStatusCode.Redirect, presence.Status);
    }

    [Fact]
    public async Task QuotingRoles_SeeEstimates_ButNotEveryCustomersInvoices()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();

        // Act
        var (quoting, approving) = await _host.InTenantAsync(tenant, async services =>
        {
            var roles = services.GetRequiredService<RoleManager<IRole>>();

            await roles.CreateAsync(new Role { RoleName = "Quoting", RoleClaims = [RoleClaim.Create(InvoicingPermissions.ManageEstimates.Name)] });
            await roles.CreateAsync(new Role { RoleName = "Margin Approval", RoleClaims = [RoleClaim.Create(InvoicingPermissions.ApproveEstimateMargins.Name)] });

            return (await PermissionsOfAsync(services, "Quoting"), await PermissionsOfAsync(services, "Margin Approval"));
        });

        // Assert
        Assert.Equal((true, false, false), quoting);
        Assert.Equal((true, false, false), approving);
    }

    [Fact]
    public void Inviting_IsRateLimitedPerUser()
    {
        // Arrange
        var invite = typeof(global::CrestApps.OrchardCore.Accounts.Controllers.AccountInvitationsController).GetMethod("Invite");

        // Act
        var group = invite.GetCustomAttributes(typeof(RateLimitGroupAttribute), inherit: true).Cast<RateLimitGroupAttribute>().SingleOrDefault();

        // Assert
        Assert.Equal([AccountsConstants.InvitationsRateLimitGroup], group?.GroupNames);
    }

    [Fact]
    public async Task ThePsaTenant_RegistersTheInvitationRateLimit()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();

        // Act
        var groups = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IOptions<RateLimitsOptions>>().Value.GroupRateLimits.Select(limit => limit.GroupName).ToList()));

        // Assert
        Assert.Contains(AccountsConstants.InvitationsRateLimitGroup, groups);
    }

    // What a user of only this role may do: see estimates, see every invoice, see the invoices of their accounts.
    private static async Task<(bool Estimates, bool AllInvoices, bool AccountInvoices)> PermissionsOfAsync(IServiceProvider services, string roleName)
    {
        var users = services.GetRequiredService<UserManager<IUser>>();
        var user = new User { UserName = $"user-{roleName.Replace(' ', '-').ToLowerInvariant()}", Email = $"{roleName.Replace(' ', '-').ToLowerInvariant()}@example.com", EmailConfirmed = true, IsEnabled = true, RoleNames = [roleName] };

        Assert.True((await users.CreateAsync(user, PsaTestHost.AdminPassword)).Succeeded);

        var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
        var authorization = services.GetRequiredService<IAuthorizationService>();

        return (
            await authorization.AuthorizeAsync(principal, InvoicingPermissions.ViewEstimates),
            await authorization.AuthorizeAsync(principal, InvoicingPermissions.ViewInvoices),
            await authorization.AuthorizeAsync(principal, InvoicingPermissions.ViewAccountInvoices));
    }

    private Task CreateUserAsync(PsaTenant tenant, string userName, bool twoFactor = false, string role = null)
        => _host.InTenantAsync(tenant, async services =>
        {
            var user = new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true, IsEnabled = true, RoleNames = role is null ? [] : [role] };
            var users = services.GetRequiredService<UserManager<IUser>>();
            var result = await users.CreateAsync(user, PsaTestHost.AdminPassword);

            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));

            if (twoFactor)
            {
                await users.SetTwoFactorEnabledAsync(user, true);
            }
        });

    private Task<string> UserIdAsync(PsaTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services => ((User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName)).UserId);

    private Task<string> CreateAccountAsync(PsaTenant tenant, string name, params (string UserName, AccountMemberRole Role)[] members)
        => _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = name;
            account.Alter<AccountMembersPart>(part => part.Members = []);
            await AddMembersAsync(services, account, members);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

    private Task SaveMembersAsync(PsaTenant tenant, string accountId, params (string UserName, AccountMemberRole Role)[] members)
        => _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.GetAsync(accountId, VersionOptions.Published);

            await AddMembersAsync(services, account, members);
            await contentManager.UpdateAsync(account);
        });

    private static async Task AddMembersAsync(IServiceProvider services, ContentItem account, (string UserName, AccountMemberRole Role)[] members)
    {
        var users = services.GetRequiredService<UserManager<IUser>>();
        var list = new List<AccountMember>();

        foreach (var (userName, role) in members)
        {
            var user = (User)await users.FindByNameAsync(userName);
            list.Add(new AccountMember { UserId = user.UserId, UserName = user.UserName, Email = user.Email, Role = role });
        }

        account.Alter<AccountMembersPart>(part => part.Members = list);
    }

    private Task<AccountMemberRole?> MemberRoleAsync(PsaTenant tenant, string accountId, string userId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var account = await services.GetRequiredService<IContentManager>().GetAsync(accountId, VersionOptions.Published);

            return account.TryGet<AccountMembersPart>(out var part) ? part.FindMember(userId)?.Role : null;
        });

    private Task<bool> IsInRoleAsync(PsaTenant tenant, string userName, string roleName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return await users.IsInRoleAsync(await users.FindByNameAsync(userName), roleName);
        });

    private Task<bool> IsTwoFactorRequiredAsync(PsaTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);

            return await services.GetRequiredService<ITwoFactorAuthenticationHandlerCoordinator>().IsRequiredAsync(user);
        });

    // Signs in as the user, reads the members page for its antiforgery token, and posts a form of it.
    // The antiforgery token is read from a page of the user's: the members page holds forms only for an admin, so a plain
    // member's token comes from Orchard Core's change password page.
    private async Task<HttpStatusCode> PostMembersPageAsync(PsaTenant tenant, string userName, string path, Dictionary<string, string> fields, string tokenPage = "account/members")
    {
        var settings = _host.GetSettings(tenant.Name);
        var cookies = await SignInCookiesAsync(tenant, userName, null, null);

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var page = new HttpRequestMessage(HttpMethod.Get, $"{settings.RequestUrlPrefix}/{tokenPage}");

        page.Headers.Add("Cookie", string.Join("; ", cookies));

        using var pageResponse = await client.SendAsync(page, TestContext.Current.CancellationToken);
        var html = await pageResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(pageResponse.StatusCode == HttpStatusCode.OK, $"The page {tokenPage} answered {pageResponse.StatusCode}.");

        var token = AntiforgeryTokenField().Match(html).Groups["token"].Value;

        Assert.False(string.IsNullOrEmpty(token), $"The page {tokenPage} has no antiforgery token.");
        var antiforgery = pageResponse.Headers.TryGetValues("Set-Cookie", out var setCookies)
            ? setCookies.Select(header => header.Split(';', 2)[0]).ToList()
            : [];

        fields["__RequestVerificationToken"] = token;

        using var post = new HttpRequestMessage(HttpMethod.Post, $"{settings.RequestUrlPrefix}/{path}")
        {
            Content = new FormUrlEncodedContent(fields),
        };

        post.Headers.Add("Cookie", string.Join("; ", cookies.Concat(antiforgery)));

        using var response = await client.SendAsync(post, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    // Sends a request with a sign-in cookie stamped as the session policy stamps it, and tells whether the answer
    // renewed that cookie.
    private async Task<(HttpStatusCode Status, bool RenewedCookie)> SendWithSessionAsync(PsaTenant tenant, string userName, HttpMethod method, string path, DateTimeOffset signedIn, DateTimeOffset lastSeen)
    {
        var settings = _host.GetSettings(tenant.Name);
        var cookies = await SignInCookiesAsync(tenant, userName, signedIn, lastSeen);
        var cookieName = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme).Cookie.Name));

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(method, $"{settings.RequestUrlPrefix}/{path}");

        if (method == HttpMethod.Post)
        {
            request.Content = new FormUrlEncodedContent([]);
        }

        request.Headers.Add("Cookie", string.Join("; ", cookies));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        var renewed = response.Headers.TryGetValues("Set-Cookie", out var setCookies) &&
            setCookies.Any(header => header.StartsWith(cookieName, StringComparison.Ordinal) && !header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

        return (response.StatusCode, renewed);
    }

    private Task<List<string>> SignInCookiesAsync(PsaTenant tenant, string userName, DateTimeOffset? signedIn, DateTimeOffset? lastSeen)
        => _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var issued = lastSeen ?? DateTimeOffset.UtcNow;
            var properties = new AuthenticationProperties { IssuedUtc = issued, ExpiresUtc = issued.AddDays(14) };

            if (signedIn is { } signedInUtc)
            {
                properties.Items[".crestapps.signedIn"] = signedInUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            }

            if (lastSeen is { } lastSeenUtc)
            {
                properties.Items[".crestapps.lastSeen"] = lastSeenUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            }

            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, properties, IdentityConstants.ApplicationScheme));
            var context = new DefaultHttpContext();

            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0]).ToList();
        });

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"(?<token>[^\"]+)\"")]
    private static partial Regex AntiforgeryTokenField();
}
