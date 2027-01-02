using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The page an e-mailed Approve link opens, over HTTP on a real tenant: an expense report moves money, so the link asks
/// a visitor who is not signed in to sign in; the approver it was sent to, signed in, confirms with the page's own form
/// (its antiforgery token included), and the decision says it came from a link. A change, a knowledge article and a kind
/// a workflow asked for, which no module registered, ask for sign-in the same way: a forwarded link decides nothing.
/// </summary>
/// <remarks>
/// Every role of the Professional Services recipe that approves expenses (Service Manager, Project Manager, Finance) is in Orchard Core's
/// list of roles that must sign in with two factors, so the approver is a Project Manager who has set up two-factor
/// sign-in, as the site requires; one who hasn't is sent to set it up before deciding anything.
/// </remarks>
[Collection(ProfessionalServicesCollection.Name)]
public sealed partial class ApprovalDecisionLinkPageTests
{
    private const string AccountId = "acc-link";

    private const string ApproverRole = "Project Manager";

    private const string WorkflowKind = "VendorContract";

    private const string PolicyName = "LinkKindApproval";

    private readonly ProfessionalServicesTestHost _host;

    public ApprovalDecisionLinkPageTests(ProfessionalServicesTestHost host)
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

    [Theory]
    [InlineData(TicketsCmdbConstants.Changes.ApprovalType)]
    [InlineData(KnowledgeLifecycleConstants.ApprovalType)]
    [InlineData(WorkflowKind)]
    public async Task Link_OfAnyKind_DecidesOnlyForTheSignedInApprover(string kind)
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var approver = await UserAsync(tenant, "kind-manager", "Service Manager", twoFactor: true);
        var other = await UserAsync(tenant, "kind-other", "Service Manager", twoFactor: true);
        var (requestId, token) = await PendingKindLinkAsync(tenant, kind, approver);
        var signIn = await SignInCookiesAsync(tenant, approver);
        var otherSignIn = await SignInCookiesAsync(tenant, other);

        // Act: whoever holds the forwarded link opens it, and posts it with a genuine antiforgery token of the site.
        using var opened = await SendAsync(tenant, HttpMethod.Get, token, cookies: [], form: null);
        var (anonymousCookies, anonymousForm) = await ReadFormAsync(tenant, "Login", cookies: []);
        using var posted = await SendAsync(tenant, HttpMethod.Post, token, anonymousCookies, anonymousForm);
        var afterForwarded = await FindRequestAsync(tenant, requestId);

        // Someone else who is signed in gets no form.
        using var openedByOther = await SendAsync(tenant, HttpMethod.Get, token, otherSignIn, form: null);
        var otherPage = await openedByOther.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // The approver, signed in, decides.
        var (cookies, form) = await ReadFormAsync(tenant, DecisionPath(token), signIn);
        using var decided = await SendAsync(tenant, HttpMethod.Post, token, cookies, form);
        var answer = await decided.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var after = await FindRequestAsync(tenant, requestId);

        // Assert: both answers send the visitor to sign in and back to the decision, and nothing was decided.
        AssertSignInAndReturn(opened);
        AssertSignInAndReturn(posted);
        Assert.Equal(ApprovalStatus.Pending, afterForwarded.Status);
        Assert.Empty(afterForwarded.Decisions);
        Assert.Empty(afterForwarded.UsedDecisionLinks);

        Assert.Equal(HttpStatusCode.OK, openedByOther.StatusCode);
        Assert.Contains("The link was sent to someone else", otherPage, StringComparison.Ordinal);
        Assert.DoesNotContain(WebUtility.HtmlEncode(afterForwarded.Title), otherPage, StringComparison.Ordinal);

        Assert.Contains("You approved the request", answer, StringComparison.Ordinal);
        Assert.Equal(ApprovalStatus.Approved, after.Status);
        Assert.Equal(approver.UserId, Assert.Single(after.Decisions).UserId);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"(?<token>[^\"]+)\"")]
    private static partial Regex AntiforgeryField();

    // A submitted expense report under the receipt limit, pending in Approvals, and an Approve link for the approver.
    private async Task<(string RequestId, string Token)> PendingLinkAsync(TestTenant tenant, string employeeName, User approver)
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

    // A pending request of a kind, asked for as the site does, and an Approve link for the approver.
    private async Task<(string RequestId, string Token)> PendingKindLinkAsync(TestTenant tenant, string kind, User approver)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The policy is saved first, as a site's administrator would have.
        await _host.InTenantAsync(tenant, async services =>
        {
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.NewAsync(cancellationToken: cancellationToken);

            policy.Name = PolicyName;
            policy.Title = "Decided by the service manager";
            policy.Types = [kind];
            policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = approver.UserId }];
            await policies.CreateAsync(policy, cancellationToken);

            return true;
        });

        return await _host.InTenantAsync(tenant, async services =>
        {
            var requestId = kind switch
            {
                TicketsCmdbConstants.Changes.ApprovalType => await RequestChangeAsync(services),
                KnowledgeLifecycleConstants.ApprovalType => await RequestArticleAsync(services),
                _ => await RequestByWorkflowAsync(services, kind),
            };
            var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, cancellationToken);
            var token = await services.GetRequiredService<ApprovalDecisionLinks>().CreateTokenAsync(request, approver.UserId, ApprovalDecisionKind.Approve);

            return (requestId, token);
        });
    }

    // A normal change with its window set, submitted by the administrator.
    private static async Task<string> RequestChangeAsync(IServiceProvider services)
    {
        var users = services.GetRequiredService<UserManager<IUser>>();
        var admin = (User)await users.FindByNameAsync(TestSiteLogin.UserName);
        var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(TestContext.Current.CancellationToken)).OrderBy(item => item.Name, StringComparer.Ordinal).First();
        var item = await services.GetRequiredService<IContentManager>().NewAsync(TicketsCmdbConstants.Changes.ContentType);
        var start = DateTime.UtcNow.Date.AddDays(1).AddHours(22);

        item.Apply(new ChangePart
        {
            Type = ChangeType.Normal,
            Reason = "Vendor security update.",
            ImplementationPlan = "Install the update and restart.",
            BackoutPlan = "Restore the saved configuration.",
            PlannedStartUtc = start,
            PlannedEndUtc = start.AddHours(2),
        });

        var created = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Ticket = item,
            ContentType = TicketsCmdbConstants.Changes.ContentType,
            Subject = "Upgrade the edge firewall",
            Body = "The firewall vendor published a security update.",
            DeskId = desk.ItemId,
            Channel = TicketsConstants.Channels.Agent,
            CreatedBy = new PartyRef(PartyKinds.User, admin.UserId),
        }, TestContext.Current.CancellationToken);
        Assert.True(created.Succeeded, string.Join(" ", created.Errors));

        var submitted = await services.GetRequiredService<ChangeService>().MoveAsync(created.Ticket.ContentItemId, ChangeState.Assessment, await PrincipalAsync(services, admin), TestContext.Current.CancellationToken);
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return (await services.GetRequiredService<ITicketService>().GetAsync(created.Ticket.ContentItemId)).GetOrCreate<ChangePart>().ApprovalRequestId;
    }

    // A draft article, asked about as publishing it in a governed category does.
    private static async Task<string> RequestArticleAsync(IServiceProvider services)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var article = await contentManager.NewAsync(KnowledgeBaseConstants.ArticleType);

        article.DisplayText = "Reset the edge firewall";
        await contentManager.CreateAsync(article, VersionOptions.Draft);

        var errors = await services.GetRequiredService<IKnowledgeArticleApprovalGateway>().RequestAsync(article, TestContext.Current.CancellationToken);
        Assert.True(errors.Count == 0, string.Join(" ", errors));

        var request = await services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(KnowledgeLifecycleConstants.ApprovalType, article.ContentItemId, cancellationToken: TestContext.Current.CancellationToken);

        return request.ItemId;
    }

    // The Request Approval task of a workflow takes any kind, with an amount, whether or not a module registered it.
    private static async Task<string> RequestByWorkflowAsync(IServiceProvider services, string kind)
    {
        var workflowType = new WorkflowType
        {
            WorkflowTypeId = Guid.NewGuid().ToString("n"),
            Name = "Vendor contract",
            IsEnabled = true,
            Activities =
            [
                new ActivityRecord
                {
                    ActivityId = Guid.NewGuid().ToString("n"),
                    Name = "RequestApprovalTask",
                    IsStart = true,
                    Properties = new JsonObject
                    {
                        ["Policy"] = PolicyName,
                        ["SubjectKind"] = kind,
                        ["SubjectId"] = "contract-1",
                        ["Title"] = "Sign the backup vendor contract",
                        ["Amount"] = "5000",
                        ["Currency"] = "USD",
                    },
                },
            ],
        };

        await services.GetRequiredService<IWorkflowTypeStore>().SaveAsync(workflowType);

        var context = await services.GetRequiredService<IWorkflowManager>().StartWorkflowAsync(workflowType);

        Assert.True(context.Output.TryGetValue("ApprovalRequestId", out var requestId), $"The workflow asked for nothing: {context.LastResult}");

        return Assert.IsType<string>(requestId);
    }

    private Task<ApprovalRequest> FindRequestAsync(TestTenant tenant, string requestId)
        => _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, TestContext.Current.CancellationToken));

    private static void AssertSignInAndReturn(HttpResponseMessage response)
    {
        var location = Uri.UnescapeDataString(response.Headers.Location?.ToString() ?? string.Empty);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Login?ReturnUrl=", location, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/approvals/decision/", location, StringComparison.OrdinalIgnoreCase);
    }

    private static string DecisionPath(string token)
        => $"approvals/decision/{Uri.EscapeDataString(token)}";

    // The cookies and the antiforgery field a page gives a browser, to post a form with.
    private async Task<(List<string> Cookies, Dictionary<string, string> Form)> ReadFormAsync(TestTenant tenant, string path, List<string> cookies)
    {
        using var page = await SendPathAsync(tenant, HttpMethod.Get, path, cookies, form: null);
        var field = AntiforgeryField().Match(await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(field.Success, $"{path} has no antiforgery field.");

        var antiforgery = page.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Select(value => value.Split(';', 2)[0]).Where(value => value.Contains("Antiforgery", StringComparison.OrdinalIgnoreCase))
            : [];

        return ([.. cookies, .. antiforgery], new Dictionary<string, string> { ["__RequestVerificationToken"] = WebUtility.HtmlDecode(field.Groups["token"].Value) });
    }

    private Task<HttpResponseMessage> SendAsync(TestTenant tenant, HttpMethod method, string token, List<string> cookies, Dictionary<string, string> form)
        => SendPathAsync(tenant, method, DecisionPath(token), cookies, form);

    private async Task<HttpResponseMessage> SendPathAsync(TestTenant tenant, HttpMethod method, string path, List<string> cookies, Dictionary<string, string> form)
    {
        var settings = _host.GetSettings(tenant.Name);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(method, $"{settings.RequestUrlPrefix}/{path}");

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
    private Task<List<string>> SignInCookiesAsync(TestTenant tenant, User user)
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

    private Task<User> UserAsync(TestTenant tenant, string name, string role, bool twoFactor = false)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = name, Email = $"{name}@example.com", EmailConfirmed = true, RoleNames = [role] }, TestSiteLogin.Password);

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
