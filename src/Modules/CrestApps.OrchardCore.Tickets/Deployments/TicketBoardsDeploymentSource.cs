using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Tickets.Boards;
using CrestApps.OrchardCore.Tickets.Recipes;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tickets.Deployments;

/// <summary>
/// Exports the boards of tickets in the shape the <c>TicketBoards</c> recipe step reads: the board's filter as its
/// <c>Query</c>, and the owner of a personal board by user name.
/// </summary>
internal sealed class TicketBoardsDeploymentSource : CatalogDeploymentSource<TicketBoardsDeploymentStep, Board>
{
    private readonly UserManager<IUser> _users;
    private readonly Dictionary<string, string> _userNames = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardsDeploymentSource"/> class.
    /// </summary>
    /// <param name="manager">The boards.</param>
    /// <param name="users">The user manager.</param>
    public TicketBoardsDeploymentSource(ICatalogManager<Board> manager, UserManager<IUser> users)
        : base(TicketBoardsRecipeStep.EntriesName, manager)
    {
        _users = users;
    }

    /// <inheritdoc/>
    protected override async Task<IEnumerable<Board>> GetEntriesAsync()
    {
        var boards = (await base.GetEntriesAsync())
            .Where(board => string.Equals(board.Source, TicketBoardSource.SourceKind, StringComparison.Ordinal))
            .ToList();

        foreach (var ownerId in boards.Select(board => board.OwnerId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            if (await _users.FindByIdAsync(ownerId) is { } user)
            {
                _userNames[ownerId] = await _users.GetUserNameAsync(user);
            }
        }

        return boards;
    }

    /// <inheritdoc/>
    protected override JsonObject Export(Board entry)
    {
        var data = base.Export(entry);

        data.Remove(nameof(Board.Source));

        if (data.Remove(nameof(Board.Filter), out var filter))
        {
            data[TicketBoardsRecipeStep.QueryProperty] = filter;
        }

        if (!string.IsNullOrEmpty(entry.OwnerId) && _userNames.TryGetValue(entry.OwnerId, out var userName))
        {
            data[BoardsConstants.OwnerUserNameProperty] = userName;
        }

        return data;
    }
}
