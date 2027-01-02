using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Boards;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The step that moves the ticket boards kept by the service desk to boards of the Boards building block, on
/// a real tenant and database: it copies each board once, with its id, and running it again changes nothing; a new site
/// seeds its board in Boards directly, and a board deleted while the step is pending stays deleted.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class BoardStepTests
{
    private readonly ProfessionalServicesTestHost _host;

    public BoardStepTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task BoardStep_RunTwice_SameBoards()
    {
        // Arrange: a personal board kept the earlier way, beside the board a new site seeds in Boards.
        var tenant = await _host.CreateTenantAsync(TicketsConstants.Features.Tickets);
        var personalId = UniqueId.GenerateId();

        await _host.InTenantAsync(tenant, async services =>
        {
            var statuses = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(TestContext.Current.CancellationToken)).OrderBy(status => status.Order).ToList();

            await services.GetRequiredService<ICatalog<TicketBoard>>().CreateAsync(new TicketBoard
            {
                ItemId = personalId,
                Name = "Mine",
                OwnerId = "someone",
                Query = new TicketQuery { DeskIds = ["support"] },
                Columns =
                [
                    new TicketBoardColumn { Id = "first", Name = "First", StatusIds = [statuses[0].ItemId] },
                    new TicketBoardColumn { Id = "rest", Name = "Rest", StatusIds = [.. statuses.Skip(1).Select(status => status.ItemId)], Limit = 3 },
                ],
            }, TestContext.Current.CancellationToken);
        });

        var earlier = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ICatalog<TicketBoard>>().GetAllAsync(TestContext.Current.CancellationToken)).Select(board => board.ItemId).Order(StringComparer.Ordinal).ToList());

        // Act
        var firstDone = await RunStepAsync(tenant);
        var afterFirst = await SnapshotAsync(tenant);
        var secondDone = await RunStepAsync(tenant);
        var afterSecond = await SnapshotAsync(tenant);

        // Assert
        Assert.True(firstDone);
        Assert.True(secondDone);
        Assert.Equal([personalId], earlier);
        Assert.Equal(2, afterFirst.Count);
        Assert.Contains(afterFirst, board => board.StartsWith(personalId + "|", StringComparison.Ordinal));
        Assert.Equal(afterFirst, afterSecond);
        var personal = Assert.Single(afterFirst, board => board.StartsWith(personalId + "|", StringComparison.Ordinal));
        Assert.StartsWith($"{personalId}|Mine|{TicketBoardSource.SourceKind}|someone|support|first:First:1:,rest:Rest:", personal, StringComparison.Ordinal);
        Assert.EndsWith(":3", personal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NewSite_SeedsItsTicketBoardInBoards_WithNothingToMove()
    {
        // Act
        var tenant = await _host.CreateTenantAsync(TicketsConstants.Features.Tickets);

        var (earlier, boards, pending) = await _host.InTenantAsync(tenant, async services => (
            await services.GetRequiredService<ICatalog<TicketBoard>>().GetAllAsync(TestContext.Current.CancellationToken),
            await services.GetRequiredService<ICatalog<Board>>().GetAllAsync(TestContext.Current.CancellationToken),
            await services.GetRequiredService<ResumableSteps>().IsPendingAsync(TicketBoardsToBoardsStep.StepName)));

        // Assert
        Assert.Empty(earlier);
        var board = Assert.Single(boards);
        Assert.Equal(("Service desk", TicketBoardSource.SourceKind), (board.Name, board.Source));
        Assert.NotEmpty(board.Columns);
        Assert.False(pending);
    }

    [Fact]
    public async Task BoardDeleted_WhileTheMoveIsPending_StaysDeleted()
    {
        // Arrange: an earlier board, copied by a pass of a move that is still pending.
        var tenant = await _host.CreateTenantAsync(TicketsConstants.Features.Tickets);
        var boardId = UniqueId.GenerateId();

        await _host.InTenantAsync(tenant, async services =>
        {
            var status = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(TestContext.Current.CancellationToken)).OrderBy(item => item.Order).First();

            await services.GetRequiredService<ICatalog<TicketBoard>>().CreateAsync(new TicketBoard
            {
                ItemId = boardId,
                Name = "Old",
                OwnerId = "someone",
                Columns = [new TicketBoardColumn { Id = "all", Name = "All", StatusIds = [status.ItemId] }],
            }, TestContext.Current.CancellationToken);
            await services.GetRequiredService<ResumableSteps>().RequestAsync(TicketBoardsToBoardsStep.StepName);
        });

        Assert.True(await RunStepAsync(tenant));

        // Act: the board is deleted, then the move runs again.
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<Board>>();

            Assert.True(await manager.DeleteAsync(await manager.FindByIdAsync(boardId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        });

        var shownWhilePending = await _host.InTenantAsync(tenant, async services =>
        {
            Assert.True(await services.GetRequiredService<ResumableSteps>().IsPendingAsync(TicketBoardsToBoardsStep.StepName));

            var shown = new List<string>();

            foreach (var fallback in services.GetServices<IBoardFallbackProvider>())
            {
                shown.AddRange((await fallback.GetBoardsAsync(TestContext.Current.CancellationToken)).Select(board => board.ItemId));
            }

            return shown;
        });

        await RunStepAsync(tenant);
        var after = await SnapshotAsync(tenant);

        // Assert
        Assert.DoesNotContain(boardId, shownWhilePending);
        Assert.DoesNotContain(after, board => board.StartsWith(boardId + "|", StringComparison.Ordinal));
    }

    private Task<bool> RunStepAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetServices<IResumableStep>()
            .Single(step => step.Name == TicketBoardsToBoardsStep.StepName)
            .RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

    // Each board as one line: id, name, source, owner, desks, and each column's id, name, number of statuses and limit.
    private Task<List<string>> SnapshotAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ICatalog<Board>>().GetAllAsync(TestContext.Current.CancellationToken))
            .Select(board => string.Join('|',
                board.ItemId,
                board.Name,
                board.Source,
                board.OwnerId,
                string.Join(',', TicketBoardSource.TicketQueryOf(board).DeskIds),
                string.Join(',', board.Columns.Select(column => $"{column.Id}:{column.Name}:{column.StatusIds.Count}:{column.Limit}"))))
            .Order(StringComparer.Ordinal)
            .ToList());
}
