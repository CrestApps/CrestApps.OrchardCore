using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Boards.ViewModels;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Boards.Controllers;

/// <summary>
/// The boards: the list of boards the user may open, the editor of a board's columns and filter, and the board itself,
/// where cards are dragged between columns. A board only ever shows the cards its source lets the user see, and every
/// move is made by the source (<see cref="IBoardService.MoveAsync"/>); this controller never writes a status.
/// </summary>
[Admin]
public sealed class BoardsController : Controller
{
    private const string ValidationPrefix = nameof(Board);

    private readonly IBoardService _boards;
    private readonly IBoardPins _pins;
    private readonly ICatalogManager<Board> _manager;
    private readonly IDisplayManager<Board> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardsController"/> class.
    /// </summary>
    public BoardsController(
        IBoardService boards,
        IBoardPins pins,
        ICatalogManager<Board> manager,
        IDisplayManager<Board> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<BoardsController> htmlLocalizer,
        IStringLocalizer<BoardsController> stringLocalizer)
    {
        _boards = boards;
        _pins = pins;
        _manager = manager;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the boards the user may open, of one source or of all.
    /// </summary>
    /// <param name="source">The source to list the boards of; empty for all.</param>
    /// <returns>The page.</returns>
    [Admin("boards", "BoardsIndex")]
    public async Task<IActionResult> Index(string source = null)
    {
        var cancellationToken = HttpContext.RequestAborted;
        var boardSource = string.IsNullOrEmpty(source) ? null : _boards.GetSource(source);

        if (!string.IsNullOrEmpty(source) && boardSource is null)
        {
            return NotFound();
        }

        IReadOnlyList<IBoardSource> sources = boardSource is null ? _boards.GetSources() : [boardSource];
        var viewable = new List<IBoardSource>();

        foreach (var item in sources)
        {
            if (await item.CanViewAsync(User, cancellationToken))
            {
                viewable.Add(item);
            }
        }

        if (viewable.Count == 0)
        {
            return Forbid();
        }

        var creatable = new List<IBoardSource>();

        foreach (var item in viewable)
        {
            if (await _boards.CanCreateAsync(User, item.Kind))
            {
                creatable.Add(item);
            }
        }

        return View(new BoardsIndexViewModel
        {
            List = new AdminListContext<Board> { Source = await _boards.ListVisibleAsync(User, boardSource?.Kind, cancellationToken) },
            Source = boardSource,
            CreatableSources = creatable,
        });
    }

    /// <summary>
    /// Shows the editor of a new board.
    /// </summary>
    /// <param name="source">The source of its cards.</param>
    /// <returns>The editor.</returns>
    [Admin("boards/create", "BoardsCreate")]
    public async Task<IActionResult> Create(string source)
    {
        if (_boards.GetSource(source) is not { } boardSource)
        {
            return NotFound();
        }

        if (!await _boards.CanCreateAsync(User, boardSource.Kind))
        {
            return Forbid();
        }

        var board = await NewBoardAsync(boardSource);

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = S["New board"],
            Editor = await _displayManager.BuildEditorAsync(board, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    /// <summary>
    /// Creates a board.
    /// </summary>
    /// <param name="source">The source of its cards.</param>
    /// <returns>The new board, or the editor with its errors.</returns>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("boards/create", "BoardsCreate")]
    public async Task<IActionResult> CreatePost(string source)
    {
        if (_boards.GetSource(source) is not { } boardSource)
        {
            return NotFound();
        }

        if (!await _boards.CanCreateAsync(User, boardSource.Kind))
        {
            return Forbid();
        }

        var board = await NewBoardAsync(boardSource);
        var editor = await _displayManager.UpdateEditorAsync(board, _updateModelAccessor.ModelUpdater, isNew: true);
        var rulesPassed = await CatalogEntryValidation.ValidateAsync(_manager, board, _updateModelAccessor.ModelUpdater, ValidationPrefix, HttpContext.RequestAborted);

        if (rulesPassed && await MayKeepAsync(board) && ModelState.IsValid)
        {
            await _manager.CreateAsync(board);
            await _notifier.SuccessAsync(H["The board {0} has been created.", board.Name]);

            return RedirectToAction(nameof(Display), new { id = board.ItemId });
        }

        return View(new EditCatalogEntryViewModel { DisplayName = S["New board"], Editor = editor });
    }

    /// <summary>
    /// Shows the editor of a board.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>The editor.</returns>
    [Admin("boards/edit/{id}", "BoardsEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        var (board, result) = await FindManageableAsync(id);

        if (result is not null)
        {
            return result;
        }

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = board.Name,
            Editor = await _displayManager.BuildEditorAsync(board, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    /// <summary>
    /// Saves a board.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>The board, or the editor with its errors.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("boards/edit/{id}", "BoardsEdit")]
    public async Task<IActionResult> EditPost(string id)
    {
        var (board, result) = await FindManageableAsync(id);

        if (result is not null)
        {
            return result;
        }

        var name = board.Name;
        var editor = await _displayManager.UpdateEditorAsync(board, _updateModelAccessor.ModelUpdater, isNew: false);
        var rulesPassed = await CatalogEntryValidation.ValidateAsync(_manager, board, _updateModelAccessor.ModelUpdater, ValidationPrefix, HttpContext.RequestAborted);

        if (rulesPassed && await MayKeepAsync(board) && ModelState.IsValid)
        {
            // A board still kept in an earlier shape of its module is created as a stored board the first time it is
            // saved.
            if (await _manager.FindByIdAsync(board.ItemId) is null)
            {
                await _manager.CreateAsync(board);
            }
            else
            {
                await _manager.UpdateAsync(board);
            }

            await _notifier.SuccessAsync(H["The board {0} has been saved.", board.Name]);

            // A board made personal or shared with a team the user isn't in may no longer be theirs to open.
            return await _boards.FindVisibleAsync(User, board.ItemId, HttpContext.RequestAborted) is null
                ? RedirectToAction(nameof(Index), new { source = board.Source })
                : RedirectToAction(nameof(Display), new { id = board.ItemId });
        }

        return View(new EditCatalogEntryViewModel { DisplayName = name, Editor = editor });
    }

    /// <summary>
    /// Deletes a board. The records on it stay as they are.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>The list.</returns>
    [HttpPost]
    [Admin("boards/delete/{id}", "BoardsDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        var (board, result) = await FindManageableAsync(id);

        if (result is not null)
        {
            return result;
        }

        // A board still kept in an earlier shape of its module isn't a stored board yet; deleting it is refused until it
        // is moved.
        if (await _manager.FindByIdAsync(board.ItemId) is { } stored && await _manager.DeleteAsync(stored))
        {
            await _notifier.SuccessAsync(H["The board {0} has been deleted.", board.Name]);
        }
        else
        {
            await _notifier.WarningAsync(H["The board {0} couldn't be deleted. Try again in a few minutes.", board.Name]);
        }

        return RedirectToAction(nameof(Index), new { source = board.Source });
    }

    /// <summary>
    /// Shows a board.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>The page.</returns>
    [Admin("board/{id}", "BoardsDisplay")]
    public async Task<IActionResult> Display(string id)
    {
        var cancellationToken = HttpContext.RequestAborted;

        if (await _boards.FindVisibleAsync(User, id, cancellationToken) is not { } board
            || _boards.GetSource(board.Source) is not { } source)
        {
            return NotFound();
        }

        return View(new BoardPageViewModel
        {
            Board = board,
            Source = source,
            Boards = [.. await _boards.ListVisibleAsync(User, board.Source, cancellationToken)],
            CanManage = await _boards.CanManageAsync(User, board),
            IsPinned = (await _pins.GetAsync(User, cancellationToken)).Contains(board.ItemId, StringComparer.Ordinal),
            HubUrl = await source.GetLiveUpdatesUrlAsync(cancellationToken),
        });
    }

    /// <summary>
    /// Pins a board to the user's admin menu, under its source's menu, or unpins it.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <param name="pinned">Whether to pin it.</param>
    /// <param name="returnUrl">The page to go back to.</param>
    /// <returns>The page the user came from.</returns>
    [HttpPost]
    [Admin("board/{id}/pin", "BoardsPin")]
    public async Task<IActionResult> Pin(string id, bool pinned, string returnUrl = null)
    {
        if (await _boards.FindVisibleAsync(User, id, HttpContext.RequestAborted) is not { } board)
        {
            return NotFound();
        }

        if (await _pins.SetAsync(User, board.ItemId, pinned, HttpContext.RequestAborted))
        {
            var menu = _boards.GetSource(board.Source)?.MenuName?.Value;

            await _notifier.SuccessAsync(pinned
                ? H["{0} is pinned to your menu, under {1}.", board.Name, menu ?? string.Empty]
                : H["{0} is no longer in your menu.", board.Name]);
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Display), new { id = board.ItemId });
    }

    /// <summary>
    /// Returns a board's columns and cards, as the user may see them.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <param name="q">The text to find in the number or title.</param>
    /// <param name="assignee">Whose cards to show, if not the board's own.</param>
    /// <returns>The columns and cards, as JSON.</returns>
    [Admin("board/{id}/data", "BoardsData")]
    [NotUserActivity]
    public async Task<IActionResult> Data(string id, string q = null, string assignee = null)
    {
        var cancellationToken = HttpContext.RequestAborted;

        if (await _boards.FindVisibleAsync(User, id, cancellationToken) is not { } board
            || _boards.GetSource(board.Source) is not { } source)
        {
            return NotFound();
        }

        var filter = new BoardFilter
        {
            Search = q,
            Assignee = source.FiltersByAssignee && assignee is BoardsConstants.Assignees.Me or BoardsConstants.Assignees.Unassigned ? assignee : null,
        };
        var columns = await _boards.LoadAsync(User, board, filter, cancellationToken);
        var statuses = await source.GetStatusesAsync(cancellationToken);
        var shown = columns.SelectMany(column => column.Statuses).Select(status => status.Id).ToHashSet(StringComparer.Ordinal);
        List<object> lanes = string.IsNullOrEmpty(board.SwimlaneField)
            ? []
            : columns.SelectMany(column => column.Cards)
                .Select(card => card.Lane)
                .Where(lane => lane is not null && !string.IsNullOrEmpty(lane.Key))
                .DistinctBy(lane => lane.Key, StringComparer.Ordinal)
                .OrderBy(lane => lane.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(lane => (object)new { key = lane.Key, name = lane.Name })
                .ToList();

        return Json(new
        {
            board = new { id = board.ItemId, name = board.Name },
            columns = columns.Select(column => new
            {
                id = column.Column.Id,
                name = column.Column.Name,
                limit = column.Column.Limit,
                defaultStatusId = column.Column.DefaultStatusId,
                total = column.Total,
                statuses = column.Statuses.Select(status => new { id = status.Id, name = status.Name, color = status.Color, group = status.Group }),
                cards = column.Cards.Select(CardOf),
            }),
            transitions = await source.GetTransitionsAsync(cancellationToken),
            hasHiddenStatuses = statuses.Any(status => !status.IsFinal && !shown.Contains(status.Id)),
            lanes,
        });
    }

    /// <summary>
    /// Moves a card to a column: the board's source moves its record to the column's status, the one chosen, or the
    /// board asks which one.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <param name="move">The move.</param>
    /// <returns>What the move did, as JSON.</returns>
    [HttpPost]
    [Admin("board/{id}/move", "BoardsMove")]
    public async Task<IActionResult> Move(string id, BoardMove move)
    {
        var cancellationToken = HttpContext.RequestAborted;

        if (move is null || await _boards.FindVisibleAsync(User, id, cancellationToken) is not { } board)
        {
            return NotFound();
        }

        var result = await _boards.MoveAsync(User, board, move, cancellationToken);

        return Json(new
        {
            succeeded = result.Succeeded,
            changed = result.Changed,
            stale = result.Stale,
            errors = result.Errors,
            warnings = result.Warnings,
            choices = result.Choices.Select(status => new { id = status.Id, name = status.Name, color = status.Color }),
            card = result.Card is null ? null : CardOf(result.Card),
        });
    }

    private static object CardOf(BoardCard card)
        => new
        {
            id = card.Id,
            number = card.Number,
            title = card.Title,
            url = card.Url,
            statusId = card.StatusId,
            statusName = card.StatusName,
            statusColor = card.StatusColor,
            group = card.Group,
            canMove = card.CanMove,
            updatedUtc = card.UpdatedUtc is { } updated ? DateTime.SpecifyKind(updated, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture) : null,
            updatedText = card.UpdatedText,
            tags = card.Tags.Select(TagOf),
            meta = card.Meta.Select(TagOf),
            lane = card.Lane is null ? null : new { key = card.Lane.Key, name = card.Lane.Name },
        };

    private static object TagOf(BoardCardTag tag)
        => new { text = tag.Text, icon = tag.Icon, title = tag.Title, color = tag.Color, variant = tag.Variant };

    private async Task<Board> NewBoardAsync(IBoardSource source)
    {
        var board = await _manager.NewAsync();
        board.Source = source.Kind;

        return board;
    }

    // The board as saved must be one the user may manage: sharing it with everybody or a team takes the source's
    // permission to manage shared boards.
    private async Task<bool> MayKeepAsync(Board board)
    {
        if (await _boards.CanManageAsync(User, board))
        {
            return true;
        }

        ModelState.AddModelError($"{ValidationPrefix}.{nameof(BoardViewModel.Sharing)}", S["You may keep boards for yourself only; sharing a board takes the permission to manage shared boards."]);

        return false;
    }

    // A board the user may not open is answered as missing; one they may open but not arrange is forbidden.
    private async Task<(Board Board, IActionResult Result)> FindManageableAsync(string id)
    {
        if (await _boards.FindVisibleAsync(User, id, HttpContext.RequestAborted) is not { } board)
        {
            return (null, NotFound());
        }

        return await _boards.CanManageAsync(User, board) ? (board, null) : (null, Forbid());
    }
}
