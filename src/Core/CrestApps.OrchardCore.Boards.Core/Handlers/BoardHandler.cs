using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Boards.Core.Handlers;

/// <summary>
/// Keeps a board sound, from the editor and from a recipe alike: a recipe's JSON is applied and its owner's user name
/// turned into this site's user; the time stamps are set; it needs a name, a registered source and an owner who is a
/// user here; and its columns: at least one and at most <see cref="Board.MaxColumns"/>, each with a name and a status
/// of the source, a status in one column only, a default that is one of the column's statuses. Each column gets an id.
/// </summary>
public sealed class BoardHandler : CatalogEntryHandlerBase<Board>
{
    // The owner names of boards being imported that match no user here, until the board is validated.
    private static readonly ConditionalWeakTable<Board, string> _unknownOwners = [];

    private readonly IBoardService _boards;
    private readonly IClock _clock;
    private readonly Lazy<IEnumerable<IBoardObserver>> _observers;
    private readonly UserManager<IUser> _users;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardHandler"/> class.
    /// </summary>
    /// <param name="boards">The board service, which knows the sources.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="observers">The board observers, resolved when used.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="users">The user manager, or <see langword="null"/> when its feature is off.</param>
    public BoardHandler(
        IBoardService boards,
        IClock clock,
        Lazy<IEnumerable<IBoardObserver>> observers,
        IStringLocalizer<BoardHandler> stringLocalizer,
        UserManager<IUser> users = null)
    {
        _boards = boards;
        _clock = clock;
        _observers = observers;
        _users = users;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task InitializingAsync(InitializingContext<Board> context, CancellationToken cancellationToken = default)
    {
        // A recipe creates the board from its JSON; the editor hands none.
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        await ResolveOwnerAsync(context.Model, context.Data);
    }

    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<Board> context, CancellationToken cancellationToken = default)
    {
        Normalize(context.Model);

        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task UpdatingAsync(UpdatingContext<Board> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        await ResolveOwnerAsync(context.Model, context.Data);
        Normalize(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;
    }

    /// <inheritdoc/>
    public override async Task DeletedAsync(DeletedContext<Board> context, CancellationToken cancellationToken = default)
    {
        // Resolved here, as an observer may reach the boards (and so this handler) itself.
        foreach (var observer in _observers.Value)
        {
            await observer.BoardDeletedAsync(context.Model, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<Board> context, CancellationToken cancellationToken = default)
    {
        var board = context.Model;

        Normalize(board);

        if (string.IsNullOrEmpty(board.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(Board.Name)]));

            return;
        }

        // A user id differs from site to site, so a board imported with an owner who isn't a user here is refused rather
        // than kept as one nobody can see.
        if (_unknownOwners.TryGetValue(board, out var unknownName))
        {
            context.Result.Fail(OwnerNotFound(board.Name, unknownName));
        }
        else if (!string.IsNullOrEmpty(board.OwnerId)
            && _users is not null
            && await _users.FindByIdAsync(board.OwnerId) is null)
        {
            context.Result.Fail(OwnerNotFound(board.Name, board.OwnerId));
        }

        if (_boards.GetSource(board.Source) is not { } source)
        {
            context.Result.Fail(new ValidationResult(S["The board {0} shows {1}, which this site doesn't have. Enable the feature that adds them first.", board.Name, board.Source ?? string.Empty], [nameof(Board.Source)]));

            return;
        }

        if (board.Columns.Count == 0)
        {
            Fail(S["Add at least one column."]);

            return;
        }

        if (board.Columns.Count > Board.MaxColumns)
        {
            Fail(S["A board has at most {0} columns.", Board.MaxColumns]);
        }

        var statuses = (await source.GetStatusesAsync(cancellationToken)).ToDictionary(status => status.Id, StringComparer.Ordinal);
        var columnOfStatus = new Dictionary<string, BoardColumn>(StringComparer.Ordinal);

        foreach (var column in board.Columns)
        {
            var name = string.IsNullOrEmpty(column.Name) ? S["(no name)"].Value : column.Name;

            if (string.IsNullOrEmpty(column.Name))
            {
                Fail(S["Each column needs a name."]);
            }

            if (column.StatusIds.Count == 0)
            {
                Fail(S["The column {0} has no status. Choose at least one.", name]);
            }

            foreach (var statusId in column.StatusIds)
            {
                if (!statuses.TryGetValue(statusId, out var status))
                {
                    Fail(S["The column {0} has a status that doesn't exist: {1}.", name, statusId]);

                    continue;
                }

                if (columnOfStatus.TryGetValue(statusId, out var other))
                {
                    Fail(S["The status {0} is in the columns {1} and {2}; a status can be in one column only.", status.Name, other.Name, name]);
                }
                else
                {
                    columnOfStatus[statusId] = column;
                }
            }

            if (!string.IsNullOrEmpty(column.DefaultStatusId) && !column.StatusIds.Contains(column.DefaultStatusId, StringComparer.Ordinal))
            {
                Fail(S["The default status of the column {0} isn't one of its statuses.", name]);
            }
        }

        if (!string.IsNullOrEmpty(board.SwimlaneField)
            && !(await source.GetSwimlaneFieldsAsync(cancellationToken)).Any(field => string.Equals(field.Name, board.SwimlaneField, StringComparison.Ordinal)))
        {
            context.Result.Fail(new ValidationResult(S["The board {0} can't be split in rows by {1}.", board.Name, board.SwimlaneField], [nameof(Board.SwimlaneField)]));
        }

        void Fail(LocalizedString message)
            => context.Result.Fail(new ValidationResult(message, [nameof(Board.Columns)]));
    }

    /// <summary>
    /// Tidies a board: trims names, drops empty and repeated statuses, and gives each column an id it keeps from save to
    /// save.
    /// </summary>
    /// <param name="board">The board.</param>
    public static void Normalize(Board board)
    {
        ArgumentNullException.ThrowIfNull(board);

        board.Name = board.Name?.Trim();
        board.Description = string.IsNullOrWhiteSpace(board.Description) ? null : board.Description.Trim();
        board.Source = board.Source?.Trim();
        board.Columns = [.. (board.Columns ?? []).Where(column => column is not null)];
        board.OwnerId = string.IsNullOrWhiteSpace(board.OwnerId) ? null : board.OwnerId;
        board.SharedWithTeamId = string.IsNullOrWhiteSpace(board.SharedWithTeamId) ? null : board.SharedWithTeamId;
        board.SwimlaneField = string.IsNullOrWhiteSpace(board.SwimlaneField) ? null : board.SwimlaneField.Trim();

        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var column in board.Columns)
        {
            column.Name = column.Name?.Trim();
            column.StatusIds = [.. (column.StatusIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal)];
            column.DefaultStatusId = string.IsNullOrWhiteSpace(column.DefaultStatusId) ? null : column.DefaultStatusId.Trim();
            column.Limit = column.Limit is > 0 ? column.Limit : null;

            // A column keeps its id from save to save, so a board open in another tab still moves cards to it.
            if (string.IsNullOrWhiteSpace(column.Id) || !ids.Add(column.Id.Trim()))
            {
                do
                {
                    column.Id = Guid.NewGuid().ToString("n")[..12];
                }
                while (!ids.Add(column.Id));
            }
            else
            {
                column.Id = column.Id.Trim();
            }
        }
    }

    // A personal board travels with its owner's user name (a user id differs from site to site), which is turned into
    // the user of this site here; a name with no user here is kept aside so validation refuses the board with that name.
    private async Task ResolveOwnerAsync(Board board, JsonNode data)
    {
        if (data is not JsonObject json
            || json[BoardsConstants.OwnerUserNameProperty] is not JsonValue value
            || !value.TryGetValue<string>(out var userName)
            || string.IsNullOrWhiteSpace(userName))
        {
            return;
        }

        var user = _users is null ? null : await _users.FindByNameAsync(userName.Trim());

        if (user is not null)
        {
            board.OwnerId = await _users.GetUserIdAsync(user);
            _unknownOwners.Remove(board);
        }
        else
        {
            _unknownOwners.AddOrUpdate(board, userName.Trim());
        }
    }

    private ValidationResult OwnerNotFound(string name, string owner)
        => new(
            S["The board {0} belongs to the user {1}, who isn't a user of this site. Add the user first, or remove its owner to bring it in as a shared board.", name, owner],
            [nameof(Board.OwnerId)]);
}
