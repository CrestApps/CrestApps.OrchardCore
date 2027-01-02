using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Tickets.Boards;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// A board of tickets keeps which tickets it shows as its filter: each column lists the board's desks, teams, ticket
/// types and assignee, in the column's statuses, narrowed by what the viewer searches for. An earlier ticket board moves
/// to Boards with everything it had.
/// </summary>
public sealed class TicketBoardSourceTests
{
    [Fact]
    public void AColumnsQuery_KeepsTheBoardsFilters_TakesTheColumnsStatuses_AndTheViewersSearch()
    {
        // Arrange
        var board = new Board
        {
            Source = TicketBoardSource.SourceKind,
            Filter = TicketBoardSource.FilterOf(new TicketQuery
            {
                DeskIds = ["it"],
                TeamIds = ["network"],
                ContentTypes = ["Incident"],
                Assignee = TicketAssignees.Me,
                Categories = [TicketStatusCategory.Solved],
                StatusIds = ["solved"],
                Sort = TicketSort.Priority,
            }),
        };

        // Act
        var query = TicketBoardSource.QueryOf(new BoardCardQuery
        {
            Board = board,
            StatusIds = ["requester", "third-party"],
            Filter = new BoardFilter { Search = " printer ", Assignee = TicketAssignees.Unassigned },
        });

        // Assert
        Assert.Equal(["it"], query.DeskIds);
        Assert.Equal(["network"], query.TeamIds);
        Assert.Equal(["Incident"], query.ContentTypes);
        Assert.Equal(["requester", "third-party"], query.StatusIds);
        Assert.Empty(query.Categories);
        Assert.Equal("printer", query.Search);
        Assert.Equal(TicketAssignees.Unassigned, query.Assignee);
        Assert.Equal(TicketSort.Priority, query.Sort);
        Assert.Equal(BoardsConstants.CardsPerColumn, query.Take);
    }

    [Fact]
    public void ABoardWithoutAFilter_ShowsEveryTicketTheViewerMaySee()
    {
        // Act
        var query = TicketBoardSource.QueryOf(new BoardCardQuery { Board = new Board(), StatusIds = ["new"], Take = 1 });

        // Assert
        Assert.Empty(query.DeskIds);
        Assert.Null(query.Assignee);
        Assert.Equal(["new"], query.StatusIds);
        Assert.Equal(1, query.Take);
    }

    [Fact]
    public void AnEarlierTicketBoard_BecomesABoardOfTickets_WithItsIdColumnsAndQuery()
    {
        // Arrange
        var earlier = new TicketBoard
        {
            ItemId = "b1",
            Name = "Support",
            Description = "Tickets by status.",
            OwnerId = "ana",
            SharedWithTeamId = null,
            Order = 3,
            CreatedUtc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            Query = new TicketQuery { DeskIds = ["support"], Sort = TicketSort.Due },
            Columns =
            [
                new TicketBoardColumn { Id = "todo", Name = "To do", StatusIds = ["new"] },
                new TicketBoardColumn { Id = "waiting", Name = "Waiting", StatusIds = ["pending", "onhold"], DefaultStatusId = "pending", Limit = 4 },
            ],
        };

        // Act
        var board = TicketBoardMapping.ToBoard(earlier);

        // Assert
        Assert.Equal(("b1", "Support", "Tickets by status.", TicketBoardSource.SourceKind, "ana", 3), (board.ItemId, board.Name, board.Description, board.Source, board.OwnerId, board.Order));
        Assert.Equal(earlier.CreatedUtc, board.CreatedUtc);
        Assert.Equal(["support"], TicketBoardSource.TicketQueryOf(board).DeskIds);
        Assert.Equal(TicketSort.Due, TicketBoardSource.TicketQueryOf(board).Sort);
        Assert.True(TicketBoardMapping.SameColumns(earlier, board));
        Assert.Equal(("pending", (int?)4), (board.Columns[1].DefaultStatusId, board.Columns[1].Limit));
    }
}
