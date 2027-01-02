using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.ProfessionalServices.Portal;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The client portal's sections on a real tenant: agreements and balances, projects with milestones and change
/// orders, and quotes. A portal user of one account can't read, guess or enumerate another account's records through the
/// pages or the services behind them, and never sees prices, costs or budgets that are internal.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed partial class PortalSectionsTests
{
    private const string InternalAdditionPrice = "4321.09";
    private const string InternalChangeOrderAmount = "1234.56";

    private readonly ProfessionalServicesTestHost _host;

    public PortalSectionsTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task PortalSections_ShowTheUsersAccountOnly_AndNoInternalFigures()
    {
        // Arrange: Contoso (Ann administers it, Cam is a plain member) and Fabrikam (Bob administers it), each with an
        // agreement, a project with a milestone and a submitted change order, and a quote; Contoso also has a draft quote.
        var tenant = await _host.CreateTenantAsync(
            ProfessionalServicesPortalConstants.Feature,
            AgreementsConstants.Features.Agreements,
            ProjectsConstants.Features.Portal,
            InvoicingConstants.Features.Estimates);

        await CreateUserAsync(tenant, "ann");
        await CreateUserAsync(tenant, "bob");
        await CreateUserAsync(tenant, "cam");
        var contoso = await CreateAccountAsync(tenant, "Contoso", ("ann", AccountMemberRole.Admin), ("cam", AccountMemberRole.Member));
        var fabrikam = await CreateAccountAsync(tenant, "Fabrikam", ("bob", AccountMemberRole.Admin));
        var a = await SeedAsync(tenant, contoso, "Contoso");
        var b = await SeedAsync(tenant, fabrikam, "Fabrikam");
        var ann = await UserIdAsync(tenant, "ann");
        var cam = await UserIdAsync(tenant, "cam");

        // Act and assert: the services list Ann's account only and find nothing of Fabrikam's.
        await _host.InTenantAsync(tenant, async services =>
        {
            var agreements = services.GetRequiredService<AgreementPortalService>();
            var projects = services.GetRequiredService<ProjectPortalService>();
            var estimates = services.GetRequiredService<EstimatePortalService>();
            var token = TestContext.Current.CancellationToken;

            Assert.Equal([a.AgreementId], (await agreements.ListAsync(ann, token)).Select(item => item.Id));
            Assert.Null(await agreements.FindAsync(ann, b.AgreementId, token));
            Assert.Equal([a.ProjectId], (await projects.GetProjectsAsync(ann, token)).Select(item => item.Id));
            Assert.Null(await projects.FindAsync(ann, b.ProjectId, token));
            Assert.Equal([a.EstimateId], (await estimates.ListAsync(ann, token)).Select(item => item.ItemId));
            Assert.Null(await estimates.FindAsync(ann, b.EstimateId, token));
            Assert.Null(await estimates.FindAsync(ann, a.DraftEstimateId, token));

            // A guessed change order: Fabrikam's, alone or under Contoso's project, can't be decided.
            Assert.Null(await projects.DecideAsync(ann, "ann", b.ProjectId, b.ChangeOrderId, approve: true, note: null, token));
            Assert.Null(await projects.DecideAsync(ann, "ann", a.ProjectId, b.ChangeOrderId, approve: true, note: null, token));

            // A plain member sees the project but doesn't decide its change orders, nor see quotes.
            Assert.False((await projects.FindAsync(cam, a.ProjectId, token)).CanDecideChangeOrders);
            Assert.Null(await projects.DecideAsync(cam, "cam", a.ProjectId, a.ChangeOrderId, approve: true, note: null, token));
            Assert.Empty(await estimates.ListAsync(cam, token));

            // Nobody signed in sees nothing.
            Assert.Empty(await agreements.ListAsync(null, token));
            Assert.Empty(await estimates.ListAsync(null, token));
        });

        // Act and assert: the pages, as Ann.
        var agreementsPage = await GetAsync(tenant, "ann", "account/agreements");
        Assert.True(agreementsPage.Status == HttpStatusCode.OK, $"account/agreements answered {agreementsPage.Status} {agreementsPage.Location}");
        Assert.Contains(a.AgreementNumber, agreementsPage.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(b.AgreementNumber, agreementsPage.Body, StringComparison.Ordinal);

        var agreementPage = await GetAsync(tenant, "ann", $"account/agreements/{a.AgreementId}");
        Assert.Equal(HttpStatusCode.OK, agreementPage.Status);
        Assert.Contains("Support hours", agreementPage.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(InternalAdditionPrice, agreementPage.Body.Replace(",", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

        var projectsPage = await GetAsync(tenant, "ann", "account/projects");
        Assert.Contains("Contoso rollout", projectsPage.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("Fabrikam rollout", projectsPage.Body, StringComparison.Ordinal);

        var projectPage = await GetAsync(tenant, "ann", $"account/projects/{a.ProjectId}");
        Assert.Equal(HttpStatusCode.OK, projectPage.Status);
        Assert.Contains("Go-live", projectPage.Body, StringComparison.Ordinal);
        Assert.Contains("More mailboxes", projectPage.Body, StringComparison.Ordinal);
        Assert.Contains("name=\"approve\"", projectPage.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(InternalChangeOrderAmount, projectPage.Body.Replace(",", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

        var quotesPage = await GetAsync(tenant, "ann", "my-estimates");
        Assert.Contains(a.EstimateNumber, quotesPage.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(b.EstimateNumber, quotesPage.Body, StringComparison.Ordinal);

        // The customer reads the status's name, not the stored value.
        Assert.Contains(">Awaiting answer<", quotesPage.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(">Sent<", quotesPage.Body, StringComparison.Ordinal);

        if (!string.IsNullOrEmpty(a.DraftEstimateNumber))
        {
            Assert.DoesNotContain(a.DraftEstimateNumber, quotesPage.Body, StringComparison.Ordinal);
        }

        var ownQuote = await GetAsync(tenant, "ann", $"my-estimates/{a.EstimateId}");
        Assert.Equal(HttpStatusCode.Redirect, ownQuote.Status);
        Assert.Contains("/estimates/view/", ownQuote.Location, StringComparison.Ordinal);

        // The account and the portal lead to each other, and the account lists the portal's pages too, the
        // estimates once, under the name Invoicing gives them.
        var accountPage = await GetAsync(tenant, "ann", "account");
        Assert.True(accountPage.Status == HttpStatusCode.OK, $"account answered {accountPage.Status} {accountPage.Location}");
        Assert.Contains("/portal\"", accountPage.Body, StringComparison.Ordinal);
        Assert.Contains("/account/agreements\"", accountPage.Body, StringComparison.Ordinal);
        Assert.Contains("/account/projects\"", accountPage.Body, StringComparison.Ordinal);
        Assert.Contains("/my-estimates\"", accountPage.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(">Quotes<", accountPage.Body, StringComparison.Ordinal);
        Assert.Contains("/portal/approvals\"", accountPage.Body, StringComparison.Ordinal);

        var portalPage = await GetAsync(tenant, "ann", "portal");
        Assert.True(portalPage.Status == HttpStatusCode.OK, $"portal answered {portalPage.Status} {portalPage.Location}");
        Assert.Contains("/account\"", portalPage.Body, StringComparison.Ordinal);
        Assert.Contains("data-section=\"Quotes\"", portalPage.Body, StringComparison.Ordinal);

        // A plain member's portal shows no administrators' section.
        var camsPortal = await GetAsync(tenant, "cam", "portal");
        Assert.Contains("data-section=\"Agreements\"", camsPortal.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("data-section=\"Quotes\"", camsPortal.Body, StringComparison.Ordinal);
        // A plain member's account lists no administrators' section.
        Assert.DoesNotContain("/portal/approvals\"", (await GetAsync(tenant, "cam", "account")).Body, StringComparison.Ordinal);

        // Guessing Fabrikam's ids finds nothing.
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(tenant, "ann", $"account/agreements/{b.AgreementId}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(tenant, "ann", $"account/projects/{b.ProjectId}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(tenant, "ann", $"my-estimates/{b.EstimateId}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(tenant, "ann", $"my-estimates/{a.DraftEstimateId}")).Status);

        // Signed out, the pages ask to sign in.
        Assert.NotEqual(HttpStatusCode.OK, (await GetAsync(tenant, null, "account/agreements")).Status);

        // Act: Ann approves Contoso's change order.
        var decided = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ProjectPortalService>()
            .DecideAsync(ann, "ann", a.ProjectId, a.ChangeOrderId, approve: true, note: "Go ahead.", TestContext.Current.CancellationToken));

        // Assert: it is applied to the budget, once, and decided by Ann.
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        Assert.Equal((ChangeOrderStatus.Applied, "ann"), (decided.Value.Status, decided.Value.DecidedBy));
        var again = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ProjectPortalService>()
            .DecideAsync(ann, "ann", a.ProjectId, a.ChangeOrderId, approve: false, note: null, TestContext.Current.CancellationToken));
        Assert.False(again.Succeeded);
    }

    [Fact]
    public async Task PortalApprovals_CountAndListEveryRequestWaitingForTheAdministrator()
    {
        // Arrange: Ann administers Contoso with Cam, and Bob administers Fabrikam. Ann's oldest approvals come first: one in
        // the usual waiting status and one in an open status, which a ticket type may name instead.
        const int newerForAnn = 105;
        const int newerForCam = 60;
        var tenant = await _host.CreateTenantAsync(ProfessionalServicesPortalConstants.Feature);

        await CreateUserAsync(tenant, "ann");
        await CreateUserAsync(tenant, "bob");
        await CreateUserAsync(tenant, "cam");
        var contoso = await CreateAccountAsync(tenant, "Contoso", ("ann", AccountMemberRole.Admin), ("cam", AccountMemberRole.Admin));
        var fabrikam = await CreateAccountAsync(tenant, "Fabrikam", ("bob", AccountMemberRole.Admin));
        var ann = await UserIdAsync(tenant, "ann");
        var bob = await UserIdAsync(tenant, "bob");
        var cam = await UserIdAsync(tenant, "cam");
        var openStatusId = await _host.InTenantAsync(tenant, async services =>
            (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(TestContext.Current.CancellationToken)).First(status => status.Category == TicketStatusCategory.Open).ItemId);

        var waiting = await CreateWaitingTicketAsync(tenant, contoso, null, [ann]);
        var waitingInOpen = await CreateWaitingTicketAsync(tenant, contoso, openStatusId, [ann]);

        // Not Ann's to decide: a step before hers is waited for, or it is another account's.
        await CreateWaitingTicketAsync(tenant, contoso, null, [cam], [ann]);
        var fabrikams = await CreateWaitingTicketAsync(tenant, fabrikam, null, [bob]);

        // More than a page of newer requests waits for Ann, among others that wait for Cam.
        await SeedWaitingTicketsAsync(tenant, waiting.Id, "ANN-", ann, newerForAnn);
        await SeedWaitingTicketsAsync(tenant, waiting.Id, "CAM-", cam, newerForCam);

        // Act
        var portal = await GetAsync(tenant, "ann", "portal");
        var approvals = await GetAsync(tenant, "ann", "portal/approvals");
        var bobs = await GetAsync(tenant, "bob", "portal/approvals");

        // Assert: the count and the list agree, and hold every request that waits for Ann and no other.
        Assert.Equal(HttpStatusCode.OK, portal.Status);
        Assert.Equal(HttpStatusCode.OK, approvals.Status);
        var expected = Enumerable.Range(0, newerForAnn).Select(index => $"ANN-{index:000}").Append(waiting.Number).Append(waitingInOpen.Number);
        var numbers = ApprovalNumber().Matches(approvals.Body).Select(match => match.Groups[1].Value).ToList();
        Assert.Equal(expected.Order(StringComparer.Ordinal), numbers.Order(StringComparer.Ordinal));
        Assert.Contains($"Requests waiting for your approval: {numbers.Count}.", portal.Body, StringComparison.Ordinal);
        Assert.Equal([fabrikams.Number], ApprovalNumber().Matches(bobs.Body).Select(match => match.Groups[1].Value));
    }

    [GeneratedRegex("professional-services-portal-approval\" data-number=\"([^\"]+)\"")]
    private static partial Regex ApprovalNumber();

    // A request that waits for its first step's approvers, made and held as the service desk does.
    private async Task<(string Id, string Number)> CreateWaitingTicketAsync(TestTenant tenant, string accountId, string waitingStatusId, params string[][] steps)
    {
        var ticketId = await _host.InTenantAsync(tenant, async services =>
        {
            var desks = await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(TestContext.Current.CancellationToken);
            var result = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
            {
                Subject = "New laptop",
                Body = "For a new colleague.",
                DeskId = desks.First(desk => desk.Audience == TicketDeskAudience.Customers).ItemId,
                Channel = TicketsConstants.Channels.Portal,
                AccountId = accountId,
            }, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Ticket.ContentItemId;
        });

        return await _host.InTenantAsync(tenant, async services =>
        {
            var result = await services.GetRequiredService<ITicketService>().StartApprovalAsync(
                ticketId,
                [.. steps.Select(approverIds => new TicketApprovalStep { Name = "Customer", ApproverIds = [.. approverIds] })],
                waitingStatusId,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return (ticketId, result.Ticket.GetOrCreate<TicketPart>().Number);
        });
    }

    // Many newer requests like one already waiting, for one approver, saved straight to the store.
    private Task SeedWaitingTicketsAsync(TestTenant tenant, string likeTicketId, string prefix, string approverId, int count)
        => _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<global::YesSql.ISession>();
            var ids = services.GetRequiredService<IContentItemIdGenerator>();
            var like = await services.GetRequiredService<ITicketService>().GetAsync(likeTicketId);
            var part = like.GetOrCreate<TicketPart>();

            for (var index = 0; index < count; index++)
            {
                var ticket = new ContentItem
                {
                    ContentType = like.ContentType,
                    DisplayText = "New laptop",
                    Latest = true,
                    Published = true,
                    CreatedUtc = like.CreatedUtc.Value.AddMinutes(1 + index),
                    ModifiedUtc = like.CreatedUtc.Value.AddMinutes(1 + index),
                };
                ticket.ContentItemId = ids.GenerateUniqueId(ticket);
                ticket.ContentItemVersionId = ids.GenerateUniqueId(ticket);
                ticket.Apply(new TicketPart
                {
                    Number = $"{prefix}{index:000}",
                    DeskId = part.DeskId,
                    StatusId = part.StatusId,
                    StatusCategory = part.StatusCategory,
                    PriorityId = part.PriorityId,
                    PriorityRank = part.PriorityRank,
                    AccountId = part.AccountId,
                    Approval = new TicketApproval { State = TicketApprovalState.Pending, Steps = [new TicketApprovalStep { Name = "Customer", ApproverIds = [approverId] }] },
                });
                await session.SaveAsync(ticket, cancellationToken: TestContext.Current.CancellationToken);
            }
        });

    private async Task<Seeded> SeedAsync(TestTenant tenant, string accountId, string name)
    {
        var seeded = await _host.InTenantAsync(tenant, async services =>
        {
            var token = TestContext.Current.CancellationToken;
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);

            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync(cancellationToken: token);
            agreement.Name = name + " support block";
            agreement.AccountId = accountId;
            agreement.Kind = AgreementKinds.BlockHours;
            agreement.Currency = "USD";
            agreement.Status = AgreementStatus.Active;
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = today.AddMonths(-1);
            agreement.Entitlements = [new AgreementEntitlement { Id = "hours", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
            agreement.Additions = [new AgreementAddition { Id = "fee", Description = "Support block", Quantity = 1m, UnitPrice = decimal.Parse(InternalAdditionPrice, System.Globalization.CultureInfo.InvariantCulture) }];
            agreement.CoverageRules = [new CoverageRule { Include = true }];
            var validation = await agreements.ValidateAsync(agreement, token);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await agreements.CreateAsync(agreement, token);

            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: token);
            project.Name = name + " rollout";
            project.AccountId = accountId;
            project.Currency = "USD";
            project.StartDate = today;
            var created = await services.GetRequiredService<IProjectService>().CreateAsync(project, token);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var milestone = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: token);
            milestone.ProjectId = created.Value.ItemId;
            milestone.Title = "Go-live";
            milestone.DurationMinutes = 0;
            var task = await services.GetRequiredService<IProjectTaskService>().CreateAsync(milestone, token);
            Assert.True(task.Succeeded, string.Join(" ", task.Errors));

            var changeOrders = services.GetRequiredService<IChangeOrderService>();
            var changeOrder = await changeOrders.CreateAsync(new ChangeOrder
            {
                ProjectId = created.Value.ItemId,
                Title = "More mailboxes",
                Description = "Migrate 40 more mailboxes.",
                EffortDeltaMinutes = 600,
                AmountDelta = decimal.Parse(InternalChangeOrderAmount, System.Globalization.CultureInfo.InvariantCulture),
            }, token);
            Assert.True(changeOrder.Succeeded, string.Join(" ", changeOrder.Errors));
            var submitted = await changeOrders.SubmitAsync(changeOrder.Value.ItemId, new ClaimsPrincipal(), token);
            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

            var estimates = services.GetRequiredService<IEstimateManager>();
            var sent = await NewEstimateAsync(estimates, accountId, name, token);
            var draft = await NewEstimateAsync(estimates, accountId, name, token);

            return new Seeded(agreement.ItemId, agreement.Number, created.Value.ItemId, changeOrder.Value.ItemId, sent.ItemId, sent.Number, draft.ItemId, draft.Number);
        });

        // Sent in its own scope, as the provider sends it.
        var result = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(seeded.EstimateId, TestContext.Current.CancellationToken));
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        var number = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IEstimateManager>().FindByIdAsync(seeded.EstimateId, TestContext.Current.CancellationToken)).Number);

        return seeded with { EstimateNumber = number };
    }

    private static async Task<Estimate> NewEstimateAsync(IEstimateManager estimates, string accountId, string name, CancellationToken token)
    {
        var estimate = await estimates.NewAsync(cancellationToken: token);
        estimate.Currency = "USD";
        estimate.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, accountId), Contact = new() { Name = name } };
        estimate.Lines = [new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 900m }];
        await estimates.CreateAsync(estimate, token);

        return estimate;
    }

    private Task CreateUserAsync(TestTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var user = new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true, IsEnabled = true };
            var users = services.GetRequiredService<UserManager<IUser>>();
            var result = await users.CreateAsync(user, TestSiteLogin.Password);

            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));

            // The Professional Services recipe requires a second factor of some roles; the test's users have one, so sign-in never stops to set it up.
            await users.SetTwoFactorEnabledAsync(user, true);
        });

    private Task<string> UserIdAsync(TestTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services => ((User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName)).UserId);

    private Task<string> CreateAccountAsync(TestTenant tenant, string name, params (string UserName, AccountMemberRole Role)[] members)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            var list = new List<AccountMember>();

            foreach (var (userName, role) in members)
            {
                var user = (User)await users.FindByNameAsync(userName);
                list.Add(new AccountMember { UserId = user.UserId, UserName = user.UserName, Email = user.Email, Role = role });
            }

            account.DisplayText = name;
            account.Alter<AccountMembersPart>(part => part.Members = list);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

    // Asks for a page signed in as the user (or signed out), without following redirects.
    private async Task<(HttpStatusCode Status, string Body, string Location)> GetAsync(TestTenant tenant, string userName, string path)
    {
        var settings = _host.GetSettings(tenant.Name);
        var cookies = userName is null ? [] : await _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var now = DateTimeOffset.UtcNow;
            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) }, IdentityConstants.ApplicationScheme));
            var context = new DefaultHttpContext();
            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0]).ToList();
        });

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.RequestUrlPrefix}/{path}");

        if (cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", cookies));
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response.Headers.Location?.ToString() ?? string.Empty);
    }

    private sealed record Seeded(
        string AgreementId,
        string AgreementNumber,
        string ProjectId,
        string ChangeOrderId,
        string EstimateId,
        string EstimateNumber,
        string DraftEstimateId,
        string DraftEstimateNumber);
}
