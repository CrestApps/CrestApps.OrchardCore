using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.ProfessionalServices.Portal;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Navigation;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Tickets;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Portal;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// The professional services portal (WP04-T07): a portal administrator sees the account's requests, a member only their own unless the
/// account shares them, and an administrator decides only their own account's requests that wait for them.
/// </summary>
public sealed class ProfessionalServicesPortalTests
{
    [Fact]
    public async Task PortalAdmin_SeesAccountTickets()
    {
        // Arrange
        await using var kit = await CreateAsync(shares: false);
        await CreateTicketAsync(kit, "u-ana", "acme");
        var bens = await CreateTicketAsync(kit, "u-ben", "acme");
        await CreateTicketAsync(kit, "u-cy", "other");

        // Act
        var result = await kit.ReadAsync(async services =>
        {
            var access = services.GetRequiredService<TicketPortalAccess>();
            var ana = await access.GetViewerAsync(CalendarTestHarness.User("u-ana"), TestContext.Current.CancellationToken);
            var (tickets, _) = await access.ListAsync(ana, organization: true, 0, 20, TestContext.Current.CancellationToken);

            return (Viewer: ana, Tickets: tickets.Select(ticket => ticket.ContentItemId).ToList());
        });

        // Assert: both of the account's requests, not the other account's.
        Assert.Equal("acme", result.Viewer.OrganizationAccountId);
        Assert.Equal(2, result.Tickets.Count);
        Assert.Contains(bens, result.Tickets);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 2)]
    public async Task PortalUser_OwnTicketsOnly_WhenSharingOff(bool shares, int accountRequests)
    {
        // Arrange
        await using var kit = await CreateAsync(shares);
        var anas = await CreateTicketAsync(kit, "u-ana", "acme");
        await CreateTicketAsync(kit, "u-ben", "acme");
        await CreateTicketAsync(kit, "u-cy", "other");

        // Act: Ben, a plain member of Acme.
        var result = await kit.ReadAsync(async services =>
        {
            var access = services.GetRequiredService<TicketPortalAccess>();
            var ben = await access.GetViewerAsync(CalendarTestHarness.User("u-ben"), TestContext.Current.CancellationToken);
            var (own, _) = await access.ListAsync(ben, organization: false, 0, 20, TestContext.Current.CancellationToken);
            var (account, _) = await access.ListAsync(ben, organization: !string.IsNullOrEmpty(ben.OrganizationAccountId), 0, 20, TestContext.Current.CancellationToken);
            var seesAnas = await access.CanSeeAsync(ben, await services.GetRequiredService<ITicketService>().GetAsync(anas), TestContext.Current.CancellationToken);

            return (Own: own.Count, Account: string.IsNullOrEmpty(ben.OrganizationAccountId) ? 0 : account.Count, SeesAnas: seesAnas, ben.AdminAccountId);
        });

        // Assert: his own request; the account's only when Acme shares them; never the other account's.
        Assert.Equal(1, result.Own);
        Assert.Equal(accountRequests, result.Account);
        Assert.Equal(shares, result.SeesAnas);
        Assert.Null(result.AdminAccountId);
    }

    [Fact]
    public void Administrator_DecidesOnlyTheirAccountsRequestsWaitingForThem()
    {
        // Arrange
        var viewer = new ProfessionalServicesPortalViewer("u-ana", "ana", "acme", "Acme", IsAdministrator: true);
        var member = viewer with { UserId = "u-ben", IsAdministrator = false };

        // Act and assert
        Assert.True(ProfessionalServicesPortalAccess.IsWaitingFor(Waiting("acme", "u-ana"), viewer));
        Assert.False(ProfessionalServicesPortalAccess.IsWaitingFor(Waiting("other", "u-ana"), viewer));
        Assert.False(ProfessionalServicesPortalAccess.IsWaitingFor(Waiting("acme", "u-someone"), viewer));
        Assert.False(ProfessionalServicesPortalAccess.IsWaitingFor(Waiting("acme", "u-ben"), member));
    }

    [Fact]
    public async Task Approvals_FindTheOldestRequestWaitingForTheViewer_BehindHundredsOfNewerOnes()
    {
        // Arrange: 250 requests, newest first. The newest, one in the middle and the oldest wait for Ana, the others for
        // somebody else.
        var requests = Enumerable.Range(0, 250)
            .Select(index => Waiting("acme", index is 0 or 125 or 249 ? "u-ana" : "u-someone", $"t-{index}"))
            .ToList();
        var (access, queries) = AccessOver(requests);

        // Act
        var waiting = await access.ListApprovalsAsync(new ProfessionalServicesPortalViewer("u-ana", "ana", "acme", "Acme", IsAdministrator: true), TestContext.Current.CancellationToken);

        // Assert: every page is read, each of the viewer's account and of the desks that serve customers only.
        Assert.Equal(["t-0", "t-125", "t-249"], waiting.Select(ticket => ticket.ContentItemId));
        Assert.All(queries, query => Assert.Equal("acme", query.AccountId));
        Assert.All(queries, query => Assert.Equal(["customers"], query.DeskIds));
    }

    [Fact]
    public async Task Approvals_ListARequestOnce_WhenANewOneMovesItToTheNextPage()
    {
        // Arrange: a request is made after the first page is read, so its last request is on the second page as well.
        var requests = Enumerable.Range(0, 150).Select(index => Waiting("acme", "u-ana", $"t-{index}")).ToList();
        var (access, _) = AccessOver(requests, afterFirstPage: () => requests.Insert(0, Waiting("acme", "u-ana", "t-new")));

        // Act
        var waiting = await access.ListApprovalsAsync(new ProfessionalServicesPortalViewer("u-ana", "ana", "acme", "Acme", IsAdministrator: true), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(Enumerable.Range(0, 150).Select(index => $"t-{index}"), waiting.Select(ticket => ticket.ContentItemId));
    }

    [Fact]
    public async Task Approvals_ReadNoRequest_ForAMemberWhoDoesNotAdministerTheAccount()
    {
        // Arrange
        var (access, queries) = AccessOver([Waiting("acme", "u-ben", "t-1")]);

        // Act
        var waiting = await access.ListApprovalsAsync(new ProfessionalServicesPortalViewer("u-ben", "ben", "acme", "Acme", IsAdministrator: false), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(waiting);
        Assert.Empty(queries);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("open")]
    [InlineData("pending")]
    public async Task Approvals_ListARequest_InWhicheverStatusItWaits(string statusId)
    {
        // Arrange: a ticket type may name any status that isn't solved or closed as the one its requests wait in.
        await using var kit = await CreateAsync(shares: false);
        var ticketId = await CreateTicketAsync(kit, "u-ben", "acme");
        var started = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().StartApprovalAsync(
            ticketId,
            [new TicketApprovalStep { Name = "Customer", ApproverIds = ["u-ana"] }],
            statusId,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(started.Succeeded, string.Join(" ", started.Errors));
        Assert.Equal(statusId, started.Ticket.GetOrCreate<TicketPart>().StatusId);

        // Act
        var waiting = await kit.ReadAsync(async services =>
        {
            var access = new ProfessionalServicesPortalAccess(
                services.GetServices<IAccountMemberService>(),
                services.GetRequiredService<ITicketService>(),
                services.GetRequiredService<CrestApps.Core.Services.ICatalog<TicketDesk>>());
            var ana = await access.GetViewerAsync(CalendarTestHarness.User("u-ana"), TestContext.Current.CancellationToken);

            return (await access.ListApprovalsAsync(ana, TestContext.Current.CancellationToken)).Select(ticket => ticket.ContentItemId).ToList();
        });

        // Assert
        Assert.Equal([ticketId], waiting);
    }

    [Theory]
    [InlineData("u-ana", true)]
    [InlineData("u-ben", false)]
    public async Task AccountMenu_LinksThePortalAndThePagesNoOtherModuleAdds(string userId, bool administrator)
    {
        // Arrange: the sections every portal startup registers.
        var menu = AccountMenu(CalendarTestHarness.User(userId));
        var builder = new NavigationBuilder();

        // Act
        await menu.BuildNavigationAsync(UsersConstants.Account.MenuName, builder);

        // Assert: the portal itself, then its own pages in portal order. Requests, Invoices, Estimates and Account members
        // come from their own modules, so the menu lists none of them twice.
        var expected = new List<string> { ProfessionalServicesPortalAccountMenu.PortalItemId, "account-portal-RequestService", "account-portal-HelpCenter" };

        if (administrator)
        {
            expected.Add("account-portal-Approvals");
        }

        expected.AddRange(["account-portal-Agreements", "account-portal-Projects"]);

        var items = builder.Build();
        Assert.Equal(expected, items.Select(item => item.Id));
        Assert.Equal("~/portal", items[0].Url);
        Assert.Equal("~/account/agreements", items.Single(item => item.Id == "account-portal-Agreements").Url);
    }

    [Fact]
    public async Task AccountMenu_AddsNothingForAVisitor_OrToAnotherMenu()
    {
        // Arrange
        var visitor = AccountMenu(new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity()));
        var signedIn = AccountMenu(CalendarTestHarness.User("u-ana"));
        var account = new NavigationBuilder();
        var admin = new NavigationBuilder();

        // Act
        await visitor.BuildNavigationAsync(UsersConstants.Account.MenuName, account);
        await signedIn.BuildNavigationAsync(NavigationConstants.AdminId, admin);

        // Assert
        Assert.Empty(account.Build());
        Assert.Empty(admin.Build());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tiles_ShowThePagesOfTheViewersAccountMenu(bool administrator)
    {
        // Arrange: the menu as /account builds it, with the modules' own items and the portal's. Invoicing's items are
        // missing, as for a person without its permission.
        using var provider = PortalServices();
        var options = provider.GetRequiredService<IOptions<ProfessionalServicesPortalOptions>>().Value;
        var builder = new NavigationBuilder();
        await AccountMenu(CalendarTestHarness.User(administrator ? "u-ana" : "u-ben")).BuildNavigationAsync(UsersConstants.Account.MenuName, builder);
        List<MenuItem> menu =
        [
            Item("account-home", "Overview", "~/account"),
            Item("account-members", "Account members", "~/account/members"),
            Item("account-tickets", "Requests", "~/account/requests"),
            Item("account-orders", "Orders", "~/my-orders"),
            .. builder.Build().Select(item => Item(item.Id, item.Text.Value, item.Url)),
        ];

        // Act
        var tiles = options.CreateTiles(menu, administrator);
        var withInvoicing = options.CreateTiles([.. menu, Item("account-estimates", "Estimates", "~/my-estimates"), Item("account-invoices", "Invoices", "~/my-invoices")], administrator);

        // Assert: portal order, each with the menu item's title and link, and no page the portal has no section for.
        string[] expected = administrator
            ? ["MyRequests", "RequestService", "HelpCenter", "Approvals", "People", "Agreements", "Projects", "Account"]
            : ["MyRequests", "RequestService", "HelpCenter", "Agreements", "Projects", "Account"];
        string[] expectedOfInvoicing = administrator ? ["MyInvoices", "Quotes"] : [];

        Assert.Equal(expected, tiles.Select(tile => tile.Section.Name));
        Assert.Equal(("Requests", "~/account/requests"), (tiles[0].Item.Text.Value, tiles[0].Item.Href));
        Assert.Equal(expectedOfInvoicing, withInvoicing.Select(tile => tile.Section.Name).Except(expected));
    }

    private static MenuItem Item(string id, string text, string href)
        => new() { Id = id, Text = new LocalizedString(text, text), Href = href };

    private static ServiceProvider PortalServices()
    {
        var services = new ServiceCollection();
        new CrestApps.OrchardCore.ProfessionalServices.Portal.Startup().ConfigureServices(services);
        new KnowledgeBaseStartup().ConfigureServices(services);
        new InvoicesStartup().ConfigureServices(services);
        new AgreementsStartup().ConfigureServices(services);
        new ProjectsStartup().ConfigureServices(services);
        new QuotesStartup().ConfigureServices(services);

        return services.BuildServiceProvider();
    }

    private static ProfessionalServicesPortalAccountMenu AccountMenu(System.Security.Claims.ClaimsPrincipal user)
    {
        using var provider = PortalServices();
        var options = provider.GetRequiredService<IOptions<ProfessionalServicesPortalOptions>>();

        return new ProfessionalServicesPortalAccountMenu(
            options,
            new ProfessionalServicesPortalAccess([Members(adminOf: "u-ana", shares: false)], Mock.Of<ITicketService>(), Mock.Of<CrestApps.Core.Services.ICatalog<TicketDesk>>()),
            // HttpContextAccessor keeps its context in one static AsyncLocal, so two menus would share a user.
            Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext { User = user }),
            new SourceTextLocalizerFactory(),
            RecipeRoundTrip.Localizer<ProfessionalServicesPortalAccountMenu>());
    }

    // The portal's access over an account's requests, newest first, read a page at a time as the ticket service reads them.
    private static (ProfessionalServicesPortalAccess Access, List<(string AccountId, IReadOnlyList<string> DeskIds)> Queries) AccessOver(List<ContentItem> requests, Action afterFirstPage = null)
    {
        var queries = new List<(string AccountId, IReadOnlyList<string> DeskIds)>();
        var tickets = new Mock<ITicketService>();
        tickets.Setup(service => service.ListAsync(It.IsAny<TicketScopedQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TicketScopedQuery scoped, CancellationToken _) =>
            {
                queries.Add((scoped.Query.AccountId, scoped.AllDeskIds));
                var page = requests.Skip(scoped.Query.Skip).Take(scoped.Query.Take).ToList();
                var total = requests.Count;

                if (queries.Count == 1)
                {
                    afterFirstPage?.Invoke();
                }

                return (page, total);
            });

        var desks = new Mock<CrestApps.Core.Services.ICatalog<TicketDesk>>();
        desks.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new TicketDesk { ItemId = "customers", Audience = TicketDeskAudience.Customers },
            new TicketDesk { ItemId = "internal", Audience = TicketDeskAudience.Internal },
        ]);

        return (new ProfessionalServicesPortalAccess([], tickets.Object, desks.Object), queries);
    }

    private static ContentItem Waiting(string accountId, string approverId, string id = null)
    {
        var ticket = new ContentItem { ContentItemId = id ?? "t-" + accountId, ContentType = TicketsConstants.DefaultContentType };
        ticket.Apply(new TicketPart
        {
            AccountId = accountId,
            Approval = new TicketApproval
            {
                State = TicketApprovalState.Pending,
                Steps = [new TicketApprovalStep { Name = "Customer", ApproverIds = [approverId] }],
            },
        });

        return ticket;
    }

    private static Task<TicketKit> CreateAsync(bool shares)
        => TicketKit.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddSingleton(provider => new SignedTokenService(provider.GetRequiredService<IDataProtectionProvider>(), provider.GetRequiredService<IClock>()));
            services.AddScoped<TicketPortalAccess>();
            services.AddSingleton(Members(adminOf: "u-ana", shares));

            var sharing = new Mock<ITicketPortalAccountSharing>();
            sharing.Setup(value => value.SharesTicketsWithMembersAsync("acme", It.IsAny<CancellationToken>())).ReturnsAsync(shares);
            services.AddSingleton(sharing.Object);
        });

    private static IAccountMemberService Members(string adminOf, bool shares)
    {
        var members = new Mock<IAccountMemberService>();
        members.Setup(service => service.FindAccountAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) =>
            {
                var account = new ContentItem { ContentItemId = "acme", DisplayText = "Acme" };
                account.Apply(new AccountMembersPart
                {
                    Members =
                    [
                        new AccountMember { UserId = "u-ana", Role = adminOf == "u-ana" ? AccountMemberRole.Admin : AccountMemberRole.Member },
                        new AccountMember { UserId = "u-ben", Role = AccountMemberRole.Member },
                    ],
                });

                return userId is "u-ana" or "u-ben" ? account : null;
            });

        return members.Object;
    }

    private static async Task<string> CreateTicketAsync(TicketKit kit, string userId, string accountId)
    {
        var result = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Subject = "Can't print",
            Body = "It jams.",
            DeskId = "support",
            Channel = TicketsConstants.Channels.Portal,
            Requester = new PartyRef(PartyKinds.User, userId),
            AccountId = accountId,
        }, TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Ticket.ContentItemId;
    }
}
