using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The page an e-mailed Approve link opens, over HTTP on a real tenant: an expense report moves money, so the link asks
/// a visitor who is not signed in to sign in; the approver it was sent to, signed in, confirms with the page's own form
/// (its antiforgery token included), and the decision says it came from a link.
/// </summary>
/// <remarks>
/// Every role of the Psa recipe that approves expenses (Service Manager, Project Manager, Finance) is in Orchard Core's
/// list of roles that must sign in with two factors, so the approver is a Project Manager who has set up two-factor
/// sign-in, as the site requires; one who hasn't is sent to set it up before deciding anything.
/// </remarks>
[Collection(PsaCollection.Name)]
public sealed partial class ApprovalDecisionLinkPageTests
{
    private const string AccountId = "acc-link";

    private const string ApproverRole = "Project Manager";

    private readonly PsaTestHost _host;

    public ApprovalDecisionLinkPageTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task ExpenseReportLink_NotSignedIn_AsksToSignIn()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Billing);
        var approver = await UserAsync(tenant, "link-manager-1", ApproverRole, twoFactor: true);
        var (_, token) = await PendingLinkAsync(tenant, "link-employee-1", approver);

        // Act
        using var response = await SendAsync(tenant, HttpMethod.Get, token, cookies: [], form: null);

        // Assert: Orchard's sign-in page, not the decision form.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("login", response.Headers.Location?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExpenseReportLink_SignedInApprover_PostsThePageAndDecides()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Billing);
        var approver = await UserAsync(tenant, "link-manager-2", ApproverRole, twoFactor: true);
        var (requestId, token) = await PendingLinkAsync(tenant, "link-employee-2", approver);
        var signIn = await SignInCookiesAsync(tenant, approver);

        // Act: open the page, then post its form as a browser would, with the antiforgery cookie and field it wrote.
        using var page = await SendAsync(tenant, HttpMethod.Get, token, signIn, form: null);
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var field = AntiforgeryField().Match(html);
        var antiforgery = page.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Select(value => value.Split(';', 2)[0]).Where(value => value.Contains("Antiforgery", StringComparison.OrdinalIgnoreCase)).ToList()
            : [];

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(field.Success, "The decision form has no antiforgery field.");

        using var posted = await SendAsync(tenant, HttpMethod.Post, token, [.. signIn, .. antiforgery], new Dictionary<string, string>
        {
            ["Note"] = "Fine.",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(field.Groups["token"].Value),
        });
        var answer = await posted.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert: approved, and the decision records the link.
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
        Assert.Contains("You approved the request", answer, StringComparison.Ordinal);

        var request = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, TestContext.Current.CancellationToken));
        var decision = Assert.Single(request.Decisions);

        Assert.Equal(ApprovalStatus.Approved, request.Status);
        Assert.Equal(approver.UserId, decision.UserId);
        Assert.True(decision.ByDecisionLink);
    }

    [Fact]
    public async Task ExpenseReportLink_SignedInApproverWithoutTwoFactor_IsSentToSetItUp()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Billing);
        var approver = await UserAsync(tenant, "link-manager-3", ApproverRole, twoFactor: false);
        var (requestId, token) = await PendingLinkAsync(tenant, "link-employee-3", approver);
        var signIn = await SignInCookiesAsync(tenant, approver);

        // Act
        using var response = await SendAsync(tenant, HttpMethod.Get, token, signIn, form: null);

        // Assert: Orchard's Security page, where two-factor sign-in is set up, not the decision form; nothing decided.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.EndsWith("/Security", response.Headers.Location?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        var request = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, TestContext.Current.CancellationToken));

        Assert.Equal(ApprovalStatus.Pending, request.Status);
        Assert.Empty(request.Decisions);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"(?<token>[^\"]+)\"")]
    private static partial Regex AntiforgeryField();

    // A submitted expense report under the receipt limit, pending in Approvals, and an Approve link for the approver.
    private async Task<(string RequestId, string Token)> PendingLinkAsync(PsaTenant tenant, string employeeName, User approver)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await UserAsync(tenant, employeeName, "Field Technician");

        return await _host.InTenantAsync(tenant, async services =>
        {
            var travel = (await services.GetRequiredService<ICatalogManager<ExpenseCategory>>().GetAllAsync(cancellationToken)).Single(category => category.Name == "Travel");
            var reports = services.GetRequiredService<IExpenseReportService>();
            var created = await reports.CreateAsync(employee.UserId, employee.UserName, "Customer visit", cancellationToken);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var saved = await reports.SaveItemAsync(created.Report.ItemId, new ExpenseItem { Id = "taxi", Date = new DateOnly(2026, 11, 16), CategoryId = travel.ItemId, Description = "Taxi to site", Merchant = "City Cabs", Amount = 20m, Currency = "USD", Billable = true, AccountId = AccountId }, cancellationToken);
            Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));

            var submitted = await reports.SubmitAsync(created.Report.ItemId, await PrincipalAsync(services, employee), cancellationToken);
            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

            var request = await services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, created.Report.ItemId, cancellationToken: cancellationToken);
            Assert.NotNull(request);

            var token = await services.GetRequiredService<ApprovalDecisionLinks>().CreateTokenAsync(request, approver.UserId, ApprovalDecisionKind.Approve);

            return (request.ItemId, token);
        });
    }

    private async Task<HttpResponseMessage> SendAsync(PsaTenant tenant, HttpMethod method, string token, List<string> cookies, Dictionary<string, string> form)
    {
        var settings = _host.GetSettings(tenant.Name);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(method, $"{settings.RequestUrlPrefix}/approvals/decision/{Uri.EscapeDataString(token)}");

        if (cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", cookies));
        }

        if (form is not null)
        {
            request.Content = new FormUrlEncodedContent(form);
        }

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // Read the body before the client goes away.
        await response.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken);

        return response;
    }

    // The sign-in cookie of a user, made as the site makes it.
    private Task<List<string>> SignInCookiesAsync(PsaTenant tenant, User user)
        => _host.InTenantAsync(tenant, async services =>
        {
            var principal = await PrincipalAsync(services, user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var now = DateTimeOffset.UtcNow;
            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) }, IdentityConstants.ApplicationScheme));
            var context = new DefaultHttpContext();

            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0]).ToList();
        });

    private Task<User> UserAsync(PsaTenant tenant, string name, string role, bool twoFactor = false)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = name, Email = $"{name}@example.com", EmailConfirmed = true, RoleNames = [role] }, PsaTestHost.AdminPassword);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            var user = await users.FindByNameAsync(name);

            if (twoFactor)
            {
                Assert.True((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded);
            }

            return (User)user;
        });

    private static async Task<ClaimsPrincipal> PrincipalAsync(IServiceProvider services, User user)
        => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(user.UserId));
}
