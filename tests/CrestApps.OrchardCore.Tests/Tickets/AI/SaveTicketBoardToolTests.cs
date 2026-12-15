using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Core;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Tickets.AI;

/// <summary>
/// <c>saveTicketBoard</c> on a real database: editing a shared board changes the stored one and never adds a second board
/// with the same id.
/// </summary>
public sealed class SaveTicketBoardToolTests
{
    [Fact]
    public async Task EditingABoard_ChangesTheStoredOne_AndKeepsWhatWasLeftOut()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await harness.RunAsync(async services =>
        {
            await services.GetRequiredService<ICatalog<TicketStatus>>().CreateAsync(new TicketStatus { ItemId = "open", Name = "Open" });
            await services.GetRequiredService<ICatalog<TicketStatus>>().CreateAsync(new TicketStatus { ItemId = "solved", Name = "Solved" });
            await services.GetRequiredService<ICatalog<TicketBoard>>().CreateAsync(new TicketBoard
            {
                ItemId = "board",
                Name = "Support",
                Description = "Everyone's board",
                SharedWithTeamId = "team",
                Columns = [new TicketBoardColumn { Id = "todo", Name = "To do", StatusIds = ["open"] }],
            });
        });

        // Act
        await harness.RunAsync(services => AgentToolTestContext.InvokeAsync(new SaveTicketBoardTool(), services, new()
        {
            ["id"] = "board",
            ["name"] = "Customer support",
            ["sharedWithTeamId"] = string.Empty,
            ["columns"] = JsonElement.Parse("""[{"id":"todo","name":"To do","statusIds":["open"]},{"name":"Done","statusIds":["solved"]}]"""),
        }));

        // Assert
        var boards = await harness.RunAsync(async services => (await services.GetRequiredService<ICatalog<TicketBoard>>().GetAllAsync(TestContext.Current.CancellationToken)).ToList(), commit: false);
        var board = Assert.Single(boards);
        Assert.Equal("board", board.ItemId);
        Assert.Equal("Customer support", board.Name);
        Assert.Equal("Everyone's board", board.Description);
        Assert.Null(board.SharedWithTeamId);
        Assert.Equal(["To do", "Done"], board.Columns.Select(column => column.Name));
        Assert.Equal("todo", board.Columns[0].Id);
    }

    private static Task<CalendarTestHarness> CreateAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddTicketsCore();
                services.AddScoped<ICatalogManager<TicketBoard>, CatalogManager<TicketBoard>>();
                services.AddScoped<ICatalogEntryHandler<TicketBoard>, TicketSettingsRecordHandler<TicketBoard>>();
                services.AddScoped<ICatalogEntryHandler<TicketBoard>, TicketBoardHandler>();
                services.AddScoped(Boards);
                services.AddSingleton(Mock.Of<IUserAccessor>(accessor => accessor.User == CalendarTestHarness.User("ana")));
            },
            TicketIndexSchema.CreateServiceDeskAsync,
            [
                new TicketSettingsRecordIndexProvider<TicketStatus, TicketStatusIndex>(),
                new TicketSettingsRecordIndexProvider<TicketBoard, TicketBoardIndex>(),
            ],
            [TicketsConstants.CollectionName]);

    // Every board is visible to the caller, read from the same store and session the tool saves to.
    private static ITicketBoardService Boards(IServiceProvider services)
    {
        var boards = new Mock<ITicketBoardService>();

        boards.Setup(service => service.FindVisibleAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((ClaimsPrincipal _, string id, CancellationToken cancellationToken) => services.GetRequiredService<ICatalog<TicketBoard>>().FindByIdAsync(id, cancellationToken).AsTask());
        boards.Setup(service => service.CanShareAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(true);
        boards.Setup(service => service.CanManageAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<TicketBoard>())).ReturnsAsync(true);

        return boards.Object;
    }
}
