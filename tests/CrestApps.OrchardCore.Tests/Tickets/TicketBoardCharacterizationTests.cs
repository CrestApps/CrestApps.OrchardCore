using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using static CrestApps.OrchardCore.Tests.Tickets.TicketBoardHarness;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Pins what ticket boards do for the people who use them, whichever code implements them: columns are sets of ticket
/// statuses; a move goes through <see cref="Tickets.Services.ITicketService.UpdateAsync"/> and nothing else; a column
/// lists only the tickets the viewer's scope covers (<see cref="Tickets.Services.ITicketAccessService.ApplyScopeAsync"/>);
/// a board is shared with everybody, a team or kept by its owner; and the <c>TicketBoards</c> recipe step brings boards
/// in. The tests talk to <see cref="TicketBoardHarness"/> only.
/// </summary>
public sealed class TicketBoardCharacterizationTests
{
    private static readonly string BoardId = global::CrestApps.Core.UniqueId.GenerateId();

    private static readonly BoardSpec _support = new()
    {
        Id = BoardId,
        Name = "Support board",
        DeskIds = ["support"],
        Columns =
        [
            new ColumnSpec("todo", "To do", [TicketKit.New.ItemId]),
            new ColumnSpec("doing", "Doing", [TicketKit.Open.ItemId], Limit: 1),
            new ColumnSpec("waiting", "Pending", [TicketKit.Pending.ItemId, OnHold.ItemId]),
            new ColumnSpec("done", "Done", [TicketKit.Solved.ItemId, "deleted-status"]),
        ],
    };

    [Fact]
    public async Task Columns_AreSetsOfStatuses_AndListTheTicketsOfTheirStatuses()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        await boards.CreateTicketAsync("First");
        var second = await boards.CreateTicketAsync("Second");
        var third = await boards.CreateTicketAsync("Third");
        await boards.SetStatusAsync(second, OnHold.ItemId);
        await boards.SetStatusAsync(third, TicketKit.Pending.ItemId);

        // Act
        var columns = await boards.LoadAsync(User("agent"), BoardId);

        // Assert
        Assert.Equal(["todo", "doing", "waiting", "done"], columns.Select(column => column.Id));
        Assert.Equal(["First"], columns[0].Subjects);
        Assert.Equal(1, columns[0].Total);
        Assert.Empty(columns[1].Subjects);
        Assert.Equal(1, columns[1].Limit);

        // Several statuses share a column, listed in the order of the status list; a status that is gone is skipped.
        Assert.Equal([TicketKit.Pending.ItemId, OnHold.ItemId], columns[2].StatusIds);
        Assert.Equal(2, columns[2].Total);
        Assert.Equal(["Second", "Third"], columns[2].Subjects.Order(StringComparer.Ordinal));
        Assert.Equal([TicketKit.Solved.ItemId], columns[3].StatusIds);
    }

    [Fact]
    public async Task AMove_GoesThroughTheTicketServicesUpdate_WithTheColumnsStatus_AndTheBoardNamed()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var ticketId = await boards.CreateTicketAsync();
        boards.Updates.Clear();

        // Act
        var result = await boards.MoveAsync(User("agent"), BoardId, ticketId, "doing", shownStatusId: TicketKit.New.ItemId);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.True(result.Changed);
        var update = Assert.Single(boards.Updates);
        Assert.Equal(TicketKit.Open.ItemId, update.StatusId);
        Assert.Contains("Support board", update.Reason, StringComparison.Ordinal);
        Assert.Equal(TicketKit.Open.ItemId, await boards.StatusOfAsync(ticketId));
        Assert.Contains(await boards.TimelineAsync(ticketId), body => body.Contains("Support board", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMoveTheTicketServiceRefuses_ComesBackWithItsReason_AndTheTicketStays()
    {
        // Arrange: a closed ticket is final.
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var ticketId = await boards.CreateTicketAsync();
        await boards.SetStatusAsync(ticketId, TicketKit.Closed.ItemId);

        // Act
        var result = await boards.MoveAsync(User("agent"), BoardId, ticketId, "doing");

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(result.Changed);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(TicketKit.Closed.ItemId, await boards.StatusOfAsync(ticketId));
    }

    [Fact]
    public async Task AColumnWithSeveralStatuses_AsksWhichOne_ThenSetsTheOneChosen()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var ticketId = await boards.CreateTicketAsync();
        boards.Updates.Clear();

        // Act
        var asked = await boards.MoveAsync(User("agent"), BoardId, ticketId, "waiting");
        var chosen = await boards.MoveAsync(User("agent"), BoardId, ticketId, "waiting", statusId: OnHold.ItemId);

        // Assert
        Assert.True(asked.NeedsChoice);
        Assert.False(asked.Succeeded);
        Assert.Equal([TicketKit.Pending.ItemId, OnHold.ItemId], asked.Choices);
        Assert.True(chosen.Succeeded, string.Join(" ", chosen.Errors));
        Assert.Equal(OnHold.ItemId, Assert.Single(boards.Updates).StatusId);
        Assert.Equal(OnHold.ItemId, await boards.StatusOfAsync(ticketId));
    }

    [Fact]
    public async Task AColumnsDefaultStatus_IsTheOneSet_AndAStatusOutsideTheColumnIsRefused()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support with
        {
            Columns = [.. _support.Columns.Select(column => column.Id == "waiting" ? column with { DefaultStatusId = OnHold.ItemId } : column)],
        });
        var byDefault = await boards.CreateTicketAsync("Default");
        var elsewhere = await boards.CreateTicketAsync("Elsewhere");

        // Act
        var defaultMove = await boards.MoveAsync(User("agent"), BoardId, byDefault, "waiting");
        var elsewhereMove = await boards.MoveAsync(User("agent"), BoardId, elsewhere, "waiting", statusId: TicketKit.Solved.ItemId);

        // Assert
        Assert.True(defaultMove.Succeeded, string.Join(" ", defaultMove.Errors));
        Assert.Equal(OnHold.ItemId, await boards.StatusOfAsync(byDefault));
        Assert.Single(elsewhereMove.Errors);
        Assert.Equal(TicketKit.New.ItemId, await boards.StatusOfAsync(elsewhere));
    }

    [Fact]
    public async Task ACardDroppedBackOnItsColumn_ChangesNothing_AndAsksNothing()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var ticketId = await boards.CreateTicketAsync();
        await boards.SetStatusAsync(ticketId, OnHold.ItemId);
        boards.Updates.Clear();

        // Act
        var result = await boards.MoveAsync(User("agent"), BoardId, ticketId, "waiting");

        // Assert
        Assert.True(result.Succeeded);
        Assert.False(result.Changed);
        Assert.Empty(boards.Updates);
    }

    [Fact]
    public async Task ATicketChangedSinceTheBoardLoaded_IsRefusedAsStale_WithoutAnUpdate()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var ticketId = await boards.CreateTicketAsync();
        await boards.SetStatusAsync(ticketId, TicketKit.Pending.ItemId);
        boards.Updates.Clear();

        // Act: the board still showed it as new.
        var result = await boards.MoveAsync(User("agent"), BoardId, ticketId, "done", shownStatusId: TicketKit.New.ItemId);

        // Assert
        Assert.True(result.Stale);
        Assert.Single(result.Errors);
        Assert.Empty(boards.Updates);
        Assert.Equal(TicketKit.Pending.ItemId, await boards.StatusOfAsync(ticketId));
    }

    [Fact]
    public async Task AUserWhoMayNotEdit_IsRefused_AndATicketTheyMayNotSee_IsNotFound()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var ticketId = await boards.CreateTicketAsync();
        boards.Updates.Clear();

        // Act
        boards.Access.Allowed.Remove(TicketOperation.Edit);
        var mayNotEdit = await boards.MoveAsync(User("agent"), BoardId, ticketId, "doing");
        boards.Access.Allowed.Clear();
        var mayNotSee = await boards.MoveAsync(User("agent"), BoardId, ticketId, "doing");

        // Assert
        Assert.Contains("may not change", Assert.Single(mayNotEdit.Errors), StringComparison.Ordinal);
        Assert.Contains("wasn't found", Assert.Single(mayNotSee.Errors), StringComparison.Ordinal);
        Assert.Empty(boards.Updates);
        Assert.Equal(TicketKit.New.ItemId, await boards.StatusOfAsync(ticketId));
    }

    [Fact]
    public async Task AColumnOverItsLimit_StillTakesCards()
    {
        // Arrange: the Doing column should hold one ticket.
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var first = await boards.CreateTicketAsync("First");
        var second = await boards.CreateTicketAsync("Second");
        await boards.MoveAsync(User("agent"), BoardId, first, "doing");

        // Act
        var result = await boards.MoveAsync(User("agent"), BoardId, second, "doing");
        var columns = await boards.LoadAsync(User("agent"), BoardId);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(2, columns[1].Total);
        Assert.Equal(1, columns[1].Limit);
    }

    [Fact]
    public async Task EveryColumn_IsListedThroughTheViewersScope_WithTheBoardsDesks_AndTheViewersFilter()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        await boards.CreateTicketAsync("Printer jams");
        boards.Access.Scoped.Clear();

        // Act
        await boards.LoadAsync(User("agent"), BoardId, search: " printer ", assignee: TicketAssignees.Unassigned);
        var scoped = boards.Access.Scoped.ToList();
        boards.Access.SeesNoDesk = true;
        var noDesk = await boards.LoadAsync(User("agent"), BoardId);

        // Assert: one scoped query per column that has a status, each with the column's statuses only.
        Assert.Equal(4, scoped.Count);
        Assert.All(scoped, query => Assert.Equal(["support"], query.DeskIds));
        Assert.All(scoped, query => Assert.Equal("printer", query.Search));
        Assert.All(scoped, query => Assert.Equal(TicketAssignees.Unassigned, query.Assignee));
        Assert.All(scoped, query => Assert.Empty(query.Categories));
        Assert.Equal([TicketKit.Pending.ItemId, OnHold.ItemId], scoped[2].StatusIds);
        Assert.All(noDesk, column => Assert.Empty(column.Subjects));
    }

    [Fact]
    public async Task ABoard_IsSharedWithEverybody_ATeam_OrKeptByItsOwner_AndNobodyWhoSeesNoDeskGetsAny()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support with { Id = "everyone", Name = "Everyone", Order = 2 });
        await boards.AddBoardAsync(_support with { Id = "it", Name = "IT", TeamId = "it-team", Order = 1 });
        await boards.AddBoardAsync(_support with { Id = "hr", Name = "HR", TeamId = "hr-team" });
        await boards.AddBoardAsync(_support with { Id = "anas", Name = "Ana's", OwnerId = "ana" });
        await boards.AddBoardAsync(_support with { Id = "bens", Name = "Ben's", OwnerId = "ben" });

        // Act
        var forAna = await boards.VisibleBoardsAsync(User("ana"));
        var anaOpensBens = await boards.CanOpenAsync(User("ana"), "bens");
        boards.Access.SeesNoDesk = true;
        var forNobody = await boards.VisibleBoardsAsync(User("ana"));

        // Assert
        Assert.Equal(["anas", "it", "everyone"], forAna);
        Assert.False(anaOpensBens);
        Assert.Empty(forNobody);
    }

    [Fact]
    public async Task OnlyTheRightPermission_ArrangesABoard_AndNobodyArrangesAnotherUsersBoard()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support with { Id = "shared", Name = "IT" });
        await boards.AddBoardAsync(_support with { Id = "anas", Name = "Mine", OwnerId = "ana" });
        var anaOwnOnly = User("ana", TicketsPermissions.ManageOwnTicketBoards);
        var benShared = User("ben", TicketsPermissions.ManageTicketBoards);
        var settingsManager = User("cleo", TicketsPermissions.ManageTicketSettings);
        var agent = User("dan");

        // Act and assert
        Assert.False(await boards.CanManageAsync(anaOwnOnly, "shared"));
        Assert.True(await boards.CanManageAsync(anaOwnOnly, "anas"));
        Assert.True(await boards.CanManageAsync(benShared, "shared"));
        Assert.False(await boards.CanManageAsync(benShared, "anas"));
        Assert.True(await boards.CanManageAsync(settingsManager, "shared"));
        Assert.False(await boards.CanManageAsync(agent, "shared"));
        Assert.Equal((true, false), await boards.CanCreateAsync(anaOwnOnly));
        Assert.Equal((true, true), await boards.CanCreateAsync(benShared));
        Assert.Equal((false, false), await boards.CanCreateAsync(agent));
    }

    [Fact]
    public async Task TheTicketBoardsRecipeStep_BringsABoardIn_WithItsColumns_AndItsOwnerByUserName()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        var step = JsonNode.Parse($$"""
            {
              "name": "{{TicketsConstants.RecipeSteps.Boards}}",
              "Boards": [
                {
                  "ItemId": "{{BoardId}}",
                  "Name": "Ana's board",
                  "OwnerUserName": "ana",
                  "Query": { "DeskIds": ["support"] },
                  "Columns": [
                    { "Name": "To do", "StatusIds": ["new"] },
                    { "Id": "waiting", "Name": "Pending", "StatusIds": ["pending", "onhold"], "DefaultStatusId": "pending", "Limit": 5 }
                  ]
                }
              ]
            }
            """).AsObject();

        // Act
        var errors = await boards.ImportAsync(step);
        var board = await boards.FindBoardAsync(BoardId);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Ana's board", board.Name);
        Assert.Equal("ana", board.OwnerId);
        Assert.Equal(["support"], board.DeskIds);
        Assert.Equal(["To do", "Pending"], board.Columns.Select(column => column.Name));
        Assert.False(string.IsNullOrEmpty(board.Columns[0].Id));
        Assert.Equal(["new"], board.Columns[0].StatusIds);
        Assert.Equal(("waiting", "Pending", "pending", (int?)5), (board.Columns[1].Id, board.Columns[1].Name, board.Columns[1].DefaultStatusId, board.Columns[1].Limit));
        Assert.Equal(["pending", "onhold"], board.Columns[1].StatusIds);
    }

    [Fact]
    public async Task TheTicketBoardsRecipeStep_UpdatesABoardById_AndRefusesAStatusInTwoColumns()
    {
        // Arrange
        await using var boards = await TicketBoardHarness.CreateAsync();
        await boards.AddBoardAsync(_support);
        var rename = JsonNode.Parse($$"""
            {
              "name": "{{TicketsConstants.RecipeSteps.Boards}}",
              "Boards": [
                {
                  "ItemId": "{{BoardId}}",
                  "Name": "Renamed",
                  "Columns": [ { "Id": "todo", "Name": "To do", "StatusIds": ["new", "open"] } ]
                }
              ]
            }
            """).AsObject();
        var broken = JsonNode.Parse($$"""
            {
              "name": "{{TicketsConstants.RecipeSteps.Boards}}",
              "Boards": [
                {
                  "Name": "Broken",
                  "Columns": [
                    { "Name": "A", "StatusIds": ["new"] },
                    { "Name": "B", "StatusIds": ["new"] }
                  ]
                }
              ]
            }
            """).AsObject();

        // Act
        var renameErrors = await boards.ImportAsync(rename);
        var brokenErrors = await boards.ImportAsync(broken);
        var board = await boards.FindBoardAsync(BoardId);

        // Assert
        Assert.Empty(renameErrors);
        Assert.Equal("Renamed", board.Name);
        Assert.Equal(["new", "open"], Assert.Single(board.Columns).StatusIds);
        Assert.NotEmpty(brokenErrors);
    }
}
