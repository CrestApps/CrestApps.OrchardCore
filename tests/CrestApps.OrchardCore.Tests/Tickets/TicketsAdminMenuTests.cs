using System.Security.Claims;
using CrestApps.OrchardCore.Agreements.Navigation;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.BusinessHours.Navigation;
using CrestApps.OrchardCore.ServiceLevels.Navigation;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Boards;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Navigation;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The help desk has one Service Desk menu (the ticket list and its own setup), and its site settings (the notification
/// templates, the AI profile) are under Settings &gt; Service Desk. The records other modules share sit under Content, like
/// Teams: business hours schedules, agreements and service level policies, each in one place. Orchard Core 4 has no
/// Configuration menu.
/// </summary>
public sealed class TicketsAdminMenuTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheListAndTheHelpDeskSetup_AreOneServiceDeskMenu(bool canViewTickets)
    {
        // Arrange
        var access = new Mock<ITicketAccessService>();
        access.Setup(value => value.GetViewScopesAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(canViewTickets
                ? new Dictionary<string, TicketViewScope> { ["support"] = TicketViewScope.All }
                : new Dictionary<string, TicketViewScope>());
        var httpContext = new Mock<IHttpContextAccessor>();
        httpContext.SetupGet(value => value.HttpContext).Returns(new DefaultHttpContext());
        var menu = new TicketsAdminMenu(
            access.Object,
            httpContext.Object,
            new PassThroughLocalizer<TicketsAdminMenu>());
        var builder = new NavigationBuilder();

        // Act
        await menu.BuildNavigationAsync(NavigationConstants.AdminId, builder);

        // Assert
        var tickets = Assert.Single(builder.Build());
        Assert.Equal("serviceDesk", tickets.Id);
        Assert.Equal("Service desk", tickets.Text.Value);
        string[] setup = ["ticketDesks", "ticketStatuses", "ticketPriorities", "ticketViews"];
        Assert.Equal(canViewTickets ? ["ticketList", "ticketBoards", .. setup] : setup, tickets.Items.OrderBy(item => item.Position).Select(item => item.Id));
    }

    [Fact]
    public async Task TheServiceDesksSiteSettings_AreUnderSettings_WithTheNotificationTemplates()
    {
        // Arrange
        var builder = new NavigationBuilder();

        // Act
        await new TicketSettingsAdminMenu(new PassThroughLocalizer<TicketSettingsAdminMenu>()).BuildNavigationAsync(NavigationConstants.AdminId, builder);

        // Assert: one Settings > Service Desk page, for those who manage the service desk, holding the notification
        // templates (and the AI profile for replies, with AI on) in one settings group.
        var settings = Assert.Single(builder.Build());
        Assert.Equal("Settings", settings.Text.Value);
        var page = Assert.Single(settings.Items);
        Assert.Equal(("serviceDeskSettings", "Service desk", "service-desk"), (page.Id, page.Text.Value, (string)page.RouteValues["groupId"]));
        Assert.Contains(page.Permissions, permission => permission.Name == TicketsPermissions.ManageTicketSettings.Name);
    }

    [Fact]
    public async Task EachBoardTheUserPinned_IsAServiceDeskItem_AfterBoards_InTheOrderPinned()
    {
        // Arrange: Ana pinned Escalations, then Triage, then a board she may no longer see.
        var access = new Mock<ITicketAccessService>();
        access.Setup(value => value.GetViewScopesAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, TicketViewScope> { ["support"] = TicketViewScope.All });
        var pins = new Mock<IBoardPins>();
        pins.Setup(value => value.GetAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(["b2", "b1", "gone"]);
        var boards = new Mock<IBoardService>();
        boards.Setup(value => value.ListVisibleAsync(It.IsAny<ClaimsPrincipal>(), TicketBoardSource.SourceKind, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Board { ItemId = "b1", Name = "Triage" }, new Board { ItemId = "b2", Name = "Escalations" }, new Board { ItemId = "b3", Name = "Unpinned" }]);
        var services = new ServiceCollection().AddSingleton(pins.Object).AddSingleton(boards.Object).BuildServiceProvider();
        var httpContext = new Mock<IHttpContextAccessor>();
        httpContext.SetupGet(value => value.HttpContext).Returns(new DefaultHttpContext());
        var menu = new TicketsAdminMenu(
            access.Object,
            httpContext.Object,
            new PassThroughLocalizer<TicketsAdminMenu>(),
            boardPins: services.GetService<IBoardPins>(),
            boards: services.GetService<IBoardService>());
        var builder = new NavigationBuilder();

        // Act
        await menu.BuildNavigationAsync(NavigationConstants.AdminId, builder);

        // Assert
        // In the menu's own order (Orchard Core's position comparer).
        var items = Assert.Single(builder.Build()).Items.OrderBy(item => item.Position, global::OrchardCore.DisplayManagement.Zones.FlatPositionComparer.Instance).ToList();
        Assert.Equal(["Tickets", "Boards", "Escalations", "Triage", "Desks"], items.Take(5).Select(item => item.Text.Value));
        var pinned = items.Skip(2).Take(2).ToList();
        Assert.Equal(("ticketBoard-b2", "Display", "Boards", "b2"), (pinned[0].Id, (string)pinned[0].RouteValues["action"], (string)pinned[0].RouteValues["controller"], (string)pinned[0].RouteValues["id"]));
    }

    [Fact]
    public async Task BusinessHoursAgreementsAndServiceLevels_AreUnderContent()
    {
        // Arrange
        var builder = new NavigationBuilder();

        // Act
        await new BusinessHoursAdminMenu(new PassThroughLocalizer<BusinessHoursAdminMenu>()).BuildNavigationAsync(NavigationConstants.AdminId, builder);
        await new AgreementsAdminMenu(new PassThroughLocalizer<AgreementsAdminMenu>()).BuildNavigationAsync(NavigationConstants.AdminId, builder);
        await new ServiceLevelsAdminMenu(new PassThroughLocalizer<ServiceLevelsAdminMenu>()).BuildNavigationAsync(NavigationConstants.AdminId, builder);

        // Assert: each provider adds its parent node (Orchard Core merges nodes of the same name into one menu), and
        // none adds a top-level item of its own.
        var items = builder.Build().SelectMany(root => root.Items.Select(item => (Root: root.Text.Value, item.Id))).Order().ToList();
        Assert.Equal([("Content", "agreements"), ("Content", "businessHoursSchedules"), ("Content", "serviceLevelPolicies")], items);
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
