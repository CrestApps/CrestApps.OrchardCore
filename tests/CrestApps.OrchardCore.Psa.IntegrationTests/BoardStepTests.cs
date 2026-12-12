using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Boards;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The step that moves the ticket boards kept by the service desk to boards of the Boards building block (WP02-T03), on
/// a real tenant and database: it copies each board once, with its id, and running it again changes nothing.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class BoardStepTests
{
    private readonly PsaTestHost _host;

    public BoardStepTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task BoardStep_RunTwice_SameBoards()
    {
        // Arrange: the board Tickets seeds, and a personal board kept the earlier way.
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
        Assert.Equal(2, earlier.Count);
        Assert.Equal(earlier, afterFirst.Select(board => board.Split('|')[0]).Order(StringComparer.Ordinal));
        Assert.Equal(afterFirst, afterSecond);
        var personal = Assert.Single(afterFirst, board => board.StartsWith(personalId + "|", StringComparison.Ordinal));
        Assert.StartsWith($"{personalId}|Mine|{TicketBoardSource.SourceKind}|someone|support|first:First:1:,rest:Rest:", personal, StringComparison.Ordinal);
        Assert.EndsWith(":3", personal, StringComparison.Ordinal);
    }

    private Task<bool> RunStepAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetServices<IResumableStep>()
            .Single(step => step.Name == TicketBoardsToBoardsStep.StepName)
            .RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

    // Each board as one line: id, name, source, owner, desks, and each column's id, name, number of statuses and limit.
    private Task<List<string>> SnapshotAsync(PsaTenant tenant)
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
