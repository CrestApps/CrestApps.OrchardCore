using System.Security.Claims;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Boards.Services;

/// <summary>
/// Keeps each user's pinned boards on their user record, so the pins follow them to any browser. A user who has not
/// pinned a board here yet keeps the pins an earlier version kept under another name
/// (<see cref="BoardOptions.EarlierPinProperties"/>), since a moved board keeps its id.
/// </summary>
internal sealed class UserBoardPins : IBoardPins
{
    private readonly UserManager<IUser> _userManager;
    private readonly BoardOptions _options;

    // The menu reads the pins on every admin page; one read per request is enough.
    private IReadOnlyList<string> _pins;
    private string _pinsUserId;

    public UserBoardPins(UserManager<IUser> userManager, IOptions<BoardOptions> options)
    {
        _userManager = userManager;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var userId = user is null ? null : _userManager.GetUserId(user);

        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        if (_pins is not null && _pinsUserId == userId)
        {
            return _pins;
        }

        _pinsUserId = userId;
        _pins = await _userManager.FindByIdAsync(userId) is User record ? PinsOf(record) : [];

        return _pins;
    }

    /// <inheritdoc/>
    public async Task<bool> SetAsync(ClaimsPrincipal user, string boardId, bool pinned, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(boardId) || user is null || await _userManager.GetUserAsync(user) is not User record)
        {
            return false;
        }

        var part = record.GetOrCreate<BoardPinsPart>();

        // The first change keeps the pins an earlier version kept.
        if (!record.Properties.ContainsKey(nameof(BoardPinsPart)))
        {
            part.BoardIds = [.. PinsOf(record)];
        }

        part.BoardIds.RemoveAll(id => string.Equals(id, boardId, StringComparison.Ordinal));

        if (pinned)
        {
            part.BoardIds.Add(boardId);
        }

        record.Put(part);
        _pins = null;

        return (await _userManager.UpdateAsync(record)).Succeeded;
    }

    private List<string> PinsOf(User record)
    {
        if (record.Properties.ContainsKey(nameof(BoardPinsPart)))
        {
            return [.. record.GetOrCreate<BoardPinsPart>().BoardIds];
        }

        foreach (var name in _options.EarlierPinProperties)
        {
            if (record.Properties[name] is JsonObject earlier && earlier[nameof(BoardPinsPart.BoardIds)] is JsonArray ids)
            {
                return [.. ids.Select(id => id?.GetValue<string>()).Where(id => !string.IsNullOrEmpty(id))];
            }
        }

        return [];
    }
}

/// <summary>
/// The boards a user pinned to the admin menu, kept on their user record.
/// </summary>
public sealed class BoardPinsPart
{
    /// <summary>
    /// Gets or sets the boards' ids, in the order pinned.
    /// </summary>
    public List<string> BoardIds { get; set; } = [];
}
