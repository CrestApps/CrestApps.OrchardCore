using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Core.Handlers;
using CrestApps.OrchardCore.Boards.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Boards;

/// <summary>
/// A board's columns are sound on save and on import: at least one column, each with a name and a status its source
/// has, a status in one column only, a default that is one of the column's statuses. A card dropped on a column gets the
/// status chosen, the column's default or its only status, and a column with several statuses and no default asks. A
/// board is open to everybody, a team or its owner.
/// </summary>
public sealed class BoardRulesTests
{
    private const string Kind = "Task";

    private static readonly string[] _statusOrder = ["new", "open", "requester", "third-party", "solved"];

    [Fact]
    public async Task ASoundBoard_IsKept_AndEachColumnGetsAnId()
    {
        // Arrange
        var board = SampleBoard();
        board.Columns.ForEach(column => column.Id = null);
        var context = new ValidatingContext<Board>(board);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.Result.Succeeded, string.Join(" ", context.Result.Errors.Select(error => error.ErrorMessage)));
        Assert.All(board.Columns, column => Assert.False(string.IsNullOrEmpty(column.Id)));
        Assert.Equal(board.Columns.Count, board.Columns.Select(column => column.Id).Distinct().Count());
    }

    [Fact]
    public async Task ABoardWithNoColumn_IsRefused()
    {
        // Arrange
        var context = new ValidatingContext<Board>(new Board { ItemId = "b1", Name = "Empty", Source = Kind });

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        var error = Assert.Single(context.Result.Errors);
        Assert.Contains(nameof(Board.Columns), error.MemberNames);
    }

    [Fact]
    public async Task ABoardOfASourceThisSiteDoesNotHave_IsRefused()
    {
        // Arrange
        var board = SampleBoard();
        board.Source = "Unknown";
        var context = new ValidatingContext<Board>(board);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        var error = Assert.Single(context.Result.Errors);
        Assert.Contains(nameof(Board.Source), error.MemberNames);
    }

    [Fact]
    public async Task AStatusInTwoColumns_IsRefused_WithBothColumnNames()
    {
        // Arrange
        var board = SampleBoard();
        board.Columns[1].StatusIds.Add("new");
        var context = new ValidatingContext<Board>(board);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        var error = Assert.Single(context.Result.Errors);
        Assert.Contains("To do", error.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("Doing", error.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("no-status")]
    [InlineData("unknown-status")]
    [InlineData("default-elsewhere")]
    [InlineData("no-name")]
    public async Task ABrokenColumn_IsRefused(string broken)
    {
        // Arrange
        var board = SampleBoard();
        var column = board.Columns[2];

        switch (broken)
        {
            case "no-status":
                column.StatusIds.Clear();
                column.DefaultStatusId = null;
                break;
            case "unknown-status":
                column.StatusIds.Add("gone");
                break;
            case "default-elsewhere":
                column.DefaultStatusId = "solved";
                break;
            case "no-name":
                column.Name = "  ";
                break;
        }

        var context = new ValidatingContext<Board>(board);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.Result.Succeeded);
        Assert.All(context.Result.Errors, error => Assert.Contains(nameof(Board.Columns), error.MemberNames));
    }

    [Fact]
    public async Task TooManyColumns_AreRefused()
    {
        // Arrange
        var board = SampleBoard();
        board.Columns = [.. Enumerable.Range(1, Board.MaxColumns + 1).Select(index => new BoardColumn { Name = $"C{index}", StatusIds = index == 1 ? ["new"] : [] })];
        var context = new ValidatingContext<Board>(board);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(context.Result.Errors, error => error.ErrorMessage.Contains(Board.MaxColumns.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [Fact]
    public void Normalizing_DropsRepeatedStatuses_AndKeepsColumnIds()
    {
        // Arrange
        var board = SampleBoard();
        board.Columns[0].StatusIds = ["new", "new", " "];
        board.Columns[1].Id = board.Columns[0].Id;
        board.Columns[2].Limit = 0;
        var firstId = board.Columns[0].Id;

        // Act
        BoardHandler.Normalize(board);

        // Assert
        Assert.Equal(["new"], board.Columns[0].StatusIds);
        Assert.Equal(firstId, board.Columns[0].Id);
        Assert.NotEqual(firstId, board.Columns[1].Id);
        Assert.Null(board.Columns[2].Limit);
    }

    [Fact]
    public void ACardShowsInTheColumnOfItsStatus()
    {
        // Arrange
        var board = SampleBoard();

        // Act and assert
        Assert.Equal("waiting", BoardColumns.ColumnOf(board, "third-party").Id);
        Assert.Equal("todo", BoardColumns.ColumnOf(board, "new").Id);
        Assert.Null(BoardColumns.ColumnOf(board, "closed"));
        Assert.Null(BoardColumns.ColumnOf(board, null));
    }

    [Fact]
    public void ADropOnAColumnWithOneStatus_GetsThatStatus()
    {
        // Act
        var target = BoardColumns.Target(SampleBoard().Columns[1], _statusOrder, "new", chosenStatusId: null);

        // Assert
        Assert.Equal(BoardTargetKind.Status, target.Kind);
        Assert.Equal("open", target.StatusId);
    }

    [Fact]
    public void ADropOnAColumnWithSeveralStatuses_AndNoDefault_AsksWhichOne_InTheStatusListsOrder()
    {
        // Arrange
        var column = SampleBoard().Columns[2];
        column.StatusIds = ["third-party", "requester"];

        // Act
        var target = BoardColumns.Target(column, _statusOrder, "open", chosenStatusId: null);

        // Assert
        Assert.Equal(BoardTargetKind.Choose, target.Kind);
        Assert.Equal(["requester", "third-party"], target.Choices);
    }

    [Fact]
    public void ADropOnAColumnWithSeveralStatuses_TakesItsDefault_OrTheStatusChosen()
    {
        // Arrange
        var column = SampleBoard().Columns[2];
        column.DefaultStatusId = "requester";

        // Act
        var byDefault = BoardColumns.Target(column, _statusOrder, "open", chosenStatusId: null);
        var chosen = BoardColumns.Target(column, _statusOrder, "open", chosenStatusId: "third-party");
        var elsewhere = BoardColumns.Target(column, _statusOrder, "open", chosenStatusId: "solved");

        // Assert
        Assert.Equal((BoardTargetKind.Status, "requester"), (byDefault.Kind, byDefault.StatusId));
        Assert.Equal((BoardTargetKind.Status, "third-party"), (chosen.Kind, chosen.StatusId));
        Assert.Equal(BoardTargetKind.NotInColumn, elsewhere.Kind);
    }

    [Fact]
    public void ADropOnItsOwnColumn_ChangesNothing_AndAsksNothing()
    {
        // Act
        var target = BoardColumns.Target(SampleBoard().Columns[2], _statusOrder, "third-party", chosenStatusId: null);

        // Assert
        Assert.Equal(BoardTargetKind.Unchanged, target.Kind);
    }

    [Fact]
    public void ADropOnAColumnWhoseStatusesAreGone_IsRefused()
    {
        // Arrange
        var column = new BoardColumn { Id = "x", Name = "Gone", StatusIds = ["deleted"] };

        // Act
        var target = BoardColumns.Target(column, _statusOrder, "new", chosenStatusId: null);

        // Assert
        Assert.Equal(BoardTargetKind.NoStatus, target.Kind);
    }

    [Theory]
    [InlineData(null, null, "ana", true)]
    [InlineData("ana", null, "ana", true)]
    [InlineData("ana", null, "ben", false)]
    [InlineData(null, "it", "ben", true)]
    [InlineData(null, "hr", "ben", false)]
    [InlineData("ana", "it", "ben", true)]
    public void ABoardIsOpenToEverybody_ATeam_OrItsOwner(string ownerId, string teamId, string userId, bool visible)
    {
        // Arrange
        var board = new Board { OwnerId = ownerId, SharedWithTeamId = teamId };
        var teams = new HashSet<string>(userId == "ben" ? ["it"] : [], StringComparer.Ordinal);

        // Act and assert
        Assert.Equal(visible, BoardColumns.IsVisible(board, userId, teams));
    }

    [Fact]
    public async Task ABoardFromARecipe_KeepsItsColumns_AndItsOwnerTravelsByUserName()
    {
        // Arrange
        var ana = Mock.Of<IUser>();
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.FindByNameAsync("ana")).ReturnsAsync(ana);
        users.Setup(manager => manager.FindByIdAsync("ana-here")).ReturnsAsync(ana);
        users.Setup(manager => manager.GetUserIdAsync(ana)).ReturnsAsync("ana-here");
        var handler = Handler(users.Object);
        var board = new Board { ItemId = "b1" };
        var json = JsonNode.Parse($$"""
            {
              "Name": "Ana's board",
              "Source": "{{Kind}}",
              "OwnerUserName": "ana",
              "Filter": { "Project": "it" },
              "Columns": [
                { "Name": "To do", "StatusIds": ["new"] },
                { "Id": "waiting", "Name": "Pending", "StatusIds": ["requester", "third-party"], "DefaultStatusId": "requester", "Limit": 5 }
              ]
            }
            """);

        // Act
        await handler.InitializingAsync(new InitializingContext<Board>(board, json), TestContext.Current.CancellationToken);
        var result = new ValidatingContext<Board>(board);
        await handler.ValidatingAsync(result, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Result.Succeeded, string.Join(" ", result.Result.Errors.Select(error => error.ErrorMessage)));
        Assert.Equal("ana-here", board.OwnerId);
        Assert.Equal("it", (string)board.Filter["Project"]);
        Assert.Equal(["To do", "Pending"], board.Columns.Select(column => column.Name));
        Assert.False(string.IsNullOrEmpty(board.Columns[0].Id));
        Assert.Equal(("waiting", "requester", (int?)5), (board.Columns[1].Id, board.Columns[1].DefaultStatusId, board.Columns[1].Limit));
    }

    [Fact]
    public async Task ABoardOwnedByAUserThisSiteDoesNotHave_IsRefused()
    {
        // Arrange
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        var handler = Handler(users.Object);
        var board = new Board { ItemId = "b1" };
        var json = JsonNode.Parse($$"""{ "Name": "Nobody's", "Source": "{{Kind}}", "OwnerUserName": "nobody", "Columns": [ { "Name": "To do", "StatusIds": ["new"] } ] }""");

        // Act
        await handler.InitializingAsync(new InitializingContext<Board>(board, json), TestContext.Current.CancellationToken);
        var result = new ValidatingContext<Board>(board);
        await handler.ValidatingAsync(result, TestContext.Current.CancellationToken);

        // Assert
        var error = Assert.Single(result.Result.Errors);
        Assert.Contains("nobody", error.ErrorMessage, StringComparison.Ordinal);
    }

    internal static Board SampleBoard()
        => new()
        {
            ItemId = "board",
            Name = "IT board",
            Source = Kind,
            Columns =
            [
                new BoardColumn { Id = "todo", Name = "To do", StatusIds = ["new"] },
                new BoardColumn { Id = "doing", Name = "Doing", StatusIds = ["open"] },
                new BoardColumn { Id = "waiting", Name = "Pending", StatusIds = ["requester", "third-party"] },
                new BoardColumn { Id = "done", Name = "Done", StatusIds = ["solved"] },
            ],
        };

    private static BoardHandler Handler(UserManager<IUser> users = null)
    {
        var services = new ServiceCollection().AddSingleton(new StatusSource());

        if (users is not null)
        {
            services.AddSingleton(users);
        }

        var provider = services.BuildServiceProvider();
        var options = new BoardOptions();
        options.Sources[Kind] = typeof(StatusSource);
        var boards = new DefaultBoardService(
            new InMemoryCatalog<Board>(),
            [],
            [],
            provider,
            Microsoft.Extensions.Options.Options.Create(options),
            Mock.Of<Microsoft.AspNetCore.Authorization.IAuthorizationService>(),
            RecipeRoundTrip.Localizer<DefaultBoardService>());

        return new BoardHandler(boards, Mock.Of<IClock>(), provider, RecipeRoundTrip.Localizer<BoardHandler>());
    }

    /// <summary>
    /// A source with five statuses and no records.
    /// </summary>
    private sealed class StatusSource : IBoardSource
    {
        public string Kind => BoardRulesTests.Kind;

        public LocalizedString DisplayName => new("Tasks", "Tasks");

        public LocalizedString BoardsTitle => new("Task Boards", "Task Boards");

        public Task<bool> CanViewAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<IReadOnlyList<BoardStatus>> GetStatusesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BoardStatus>>([.. _statusOrder.Select(id => new BoardStatus { Id = id, Name = id })]);

        public Task<IReadOnlyList<BoardColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BoardColumn>>([]);

        public Task<BoardCardPage> GetCardsAsync(BoardCardQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult(new BoardCardPage());

        public Task<BoardCardState> GetCardStateAsync(string cardId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult<BoardCardState>(null);

        public Task<BoardSourceMoveResult> MoveAsync(BoardSourceMove move, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult(new BoardSourceMoveResult());
    }
}
