using System.Security.Claims;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Boards;

/// <summary>
/// The board service over a board source it knows nothing about: cards come only from the source, as the viewer may
/// see them, and a move is always made by the source, never by the board.
/// </summary>
public sealed class BoardServiceTests
{
    private const string Kind = "Task";

    [Fact]
    public async Task Move_CallsSourceMove_NeverWritesStatus()
    {
        // Arrange
        var source = new FakeSource();
        source.Add("c1", "todo", "ana");
        var (service, boards) = Create(source);
        var board = await AddBoardAsync(boards);
        var ana = User("ana");

        // Act
        var result = await service.MoveAsync(ana, board, new BoardMove { CardId = "c1", ColumnId = "doing", ShownStatusId = "todo" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.True(result.Changed);
        var move = Assert.Single(source.Moves);
        Assert.Equal(("c1", "doing", "doing"), (move.CardId, move.Column.Id, move.StatusId));
        Assert.Same(board, move.Board);
        Assert.Equal("ana", move.Viewer);
        Assert.Equal("doing", source.StatusOf("c1"));
        Assert.Equal(0, boards.UpdateCount);
        Assert.Equal(["todo", "doing", "done"], board.Columns.Select(column => column.StatusIds.Single()));
    }

    [Fact]
    public async Task Move_RefusedBySource_ReturnsItsErrors_AndChangesNothing()
    {
        // Arrange
        var source = new FakeSource { Refusal = "The task is locked." };
        source.Add("c1", "todo", "ana");
        var (service, boards) = Create(source);
        var board = await AddBoardAsync(boards);

        // Act
        var result = await service.MoveAsync(User("ana"), board, new BoardMove { CardId = "c1", ColumnId = "done" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(["The task is locked."], result.Errors);
        Assert.Equal("todo", source.StatusOf("c1"));
    }

    [Fact]
    public async Task Cards_FilteredBySourceAccess()
    {
        // Arrange
        var source = new FakeSource();
        source.Add("c1", "todo", "ana");
        source.Add("c2", "todo", "ben");
        source.Add("c3", "doing", "ana", "ben");
        var (service, boards) = Create(source);
        var board = await AddBoardAsync(boards);

        // Act
        var forAna = await service.LoadAsync(User("ana"), board, cancellationToken: TestContext.Current.CancellationToken);
        var forBen = await service.LoadAsync(User("ben"), board, cancellationToken: TestContext.Current.CancellationToken);
        var benMovesAnas = await service.MoveAsync(User("ben"), board, new BoardMove { CardId = "c1", ColumnId = "done" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["c1"], forAna[0].Cards.Select(card => card.Id));
        Assert.Equal(["c3"], forAna[1].Cards.Select(card => card.Id));
        Assert.Equal(["c2"], forBen[0].Cards.Select(card => card.Id));
        Assert.Equal(1, forBen[0].Total);
        Assert.All(source.Queries, query => Assert.NotEmpty(query.StatusIds));
        Assert.Contains("wasn't found", Assert.Single(benMovesAnas.Errors), StringComparison.Ordinal);
        Assert.Empty(source.Moves);
    }

    [Fact]
    public async Task Boards_OfASourceTheUserMayNotView_AreHidden()
    {
        // Arrange
        var source = new FakeSource();
        source.Viewers.Remove("carl");
        var (service, boards) = Create(source);
        await AddBoardAsync(boards);

        // Act
        var forAna = await service.ListVisibleAsync(User("ana"), cancellationToken: TestContext.Current.CancellationToken);
        var forCarl = await service.ListVisibleAsync(User("carl"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(forAna);
        Assert.Empty(forCarl);
    }

    [Fact]
    public async Task WipLimitExceeded_Warns()
    {
        // Arrange
        var source = new FakeSource();
        source.Add("c1", "todo", "ana");
        source.Add("c2", "doing", "ana");
        var (service, boards) = Create(source);
        var board = await AddBoardAsync(boards);
        board.Columns[1].Limit = 1;

        // Act
        var result = await service.MoveAsync(User("ana"), board, new BoardMove { CardId = "c1", ColumnId = "doing" }, TestContext.Current.CancellationToken);
        var columns = await service.LoadAsync(User("ana"), board, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.True(result.Changed);
        Assert.Contains("limit of 1", Assert.Single(result.Warnings), StringComparison.Ordinal);
        Assert.True(columns[1].OverLimit);
        Assert.Equal(2, columns[1].Total);
    }

    [Fact]
    public async Task WithinWipLimit_DoesNotWarn()
    {
        // Arrange
        var source = new FakeSource();
        source.Add("c1", "todo", "ana");
        var (service, boards) = Create(source);
        var board = await AddBoardAsync(boards);
        board.Columns[1].Limit = 1;

        // Act
        var result = await service.MoveAsync(User("ana"), board, new BoardMove { CardId = "c1", ColumnId = "doing" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Changed);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task Move_TellsObservers_AfterTheSourceMoved()
    {
        // Arrange
        var source = new FakeSource();
        source.Add("c1", "todo", "ana");
        var observer = new RecordingObserver();
        var (service, boards) = Create(source, observer);
        var board = await AddBoardAsync(boards);

        // Act
        await service.MoveAsync(User("ana"), board, new BoardMove { CardId = "c1", ColumnId = "done" }, TestContext.Current.CancellationToken);

        // Assert
        var moved = Assert.Single(observer.Moves);
        Assert.Equal(("c1", "todo", "done", "done"), (moved.CardId, moved.PreviousStatusId, moved.StatusId, moved.Column.Id));
    }

    private static (DefaultBoardService Service, InMemoryCatalog<Board> Boards) Create(FakeSource source, IBoardObserver observer = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(source);
        var provider = services.BuildServiceProvider();
        var options = new BoardOptions();
        options.Sources[Kind] = typeof(FakeSource);
        var boards = new InMemoryCatalog<Board>();
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var service = new DefaultBoardService(
            boards,
            [],
            observer is null ? [] : [observer],
            provider,
            Options.Create(options),
            authorization.Object,
            RecipeRoundTrip.Localizer<DefaultBoardService>());

        return (service, boards);
    }

    private static async Task<Board> AddBoardAsync(InMemoryCatalog<Board> boards)
    {
        var board = new Board
        {
            ItemId = "b1",
            Name = "Sprint",
            Source = Kind,
            Columns =
            [
                new BoardColumn { Id = "todo", Name = "To do", StatusIds = ["todo"] },
                new BoardColumn { Id = "doing", Name = "Doing", StatusIds = ["doing"] },
                new BoardColumn { Id = "done", Name = "Done", StatusIds = ["done"] },
            ],
        };

        await boards.CreateAsync(board, TestContext.Current.CancellationToken);

        return board;
    }

    private static ClaimsPrincipal User(string userId)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, userId)], "test"));

    private sealed class RecordingObserver : IBoardObserver
    {
        public List<BoardCardMoved> Moves { get; } = [];

        public Task CardMovedAsync(BoardCardMoved change, CancellationToken cancellationToken = default)
        {
            Moves.Add(change);

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A source of tasks, each seen by some users only; it records every query and every move.
    /// </summary>
    private sealed class FakeSource : IBoardSource
    {
        private readonly Dictionary<string, (string Status, HashSet<string> Viewers)> _records = new(StringComparer.Ordinal);

        public HashSet<string> Viewers { get; } = ["ana", "ben", "carl"];

        public List<BoardCardQuery> Queries { get; } = [];

        public List<(Board Board, BoardColumn Column, string CardId, string StatusId, string Viewer)> Moves { get; } = [];

        public string Refusal { get; set; }

        public string Kind => BoardServiceTests.Kind;

        public LocalizedString DisplayName => new("Tasks", "Tasks");

        public LocalizedString BoardsTitle => new("Task Boards", "Task Boards");

        public void Add(string id, string status, params string[] viewers)
            => _records[id] = (status, [.. viewers]);

        public string StatusOf(string id)
            => _records[id].Status;

        public Task<bool> CanViewAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult(Viewers.Contains(IdOf(user)));

        public Task<IReadOnlyList<BoardStatus>> GetStatusesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BoardStatus>>([new BoardStatus { Id = "todo", Name = "To do" }, new BoardStatus { Id = "doing", Name = "Doing" }, new BoardStatus { Id = "done", Name = "Done", IsFinal = true }]);

        public Task<IReadOnlyList<BoardColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BoardColumn>>([]);

        public Task<BoardCardPage> GetCardsAsync(BoardCardQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
        {
            Queries.Add(query);

            var cards = _records
                .Where(record => record.Value.Viewers.Contains(IdOf(viewer)) && query.StatusIds.Contains(record.Value.Status))
                .OrderBy(record => record.Key, StringComparer.Ordinal)
                .Select(record => CardOf(record.Key))
                .ToList();

            return Task.FromResult(new BoardCardPage { Cards = [.. cards.Take(query.Take)], Total = cards.Count });
        }

        public Task<BoardCardState> GetCardStateAsync(string cardId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult(_records.TryGetValue(cardId, out var record) && record.Viewers.Contains(IdOf(viewer))
                ? new BoardCardState { Id = cardId, Name = "task " + cardId, StatusId = record.Status, CanEdit = true }
                : null);

        public Task<BoardSourceMoveResult> MoveAsync(BoardSourceMove move, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
        {
            Moves.Add((move.Board, move.Column, move.CardId, move.StatusId, IdOf(viewer)));

            if (Refusal is not null)
            {
                return Task.FromResult(new BoardSourceMoveResult { Errors = [Refusal] });
            }

            _records[move.CardId] = (move.StatusId, _records[move.CardId].Viewers);

            return Task.FromResult(new BoardSourceMoveResult { Card = CardOf(move.CardId) });
        }

        private BoardCard CardOf(string id)
            => new() { Id = id, Number = id, Title = "Task " + id, StatusId = _records[id].Status, CanMove = true };

        private static string IdOf(ClaimsPrincipal user)
            => user?.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
