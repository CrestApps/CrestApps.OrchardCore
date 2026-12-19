using System.Security.Claims;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Boards.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Boards.Drivers;

/// <summary>
/// The row and the editor of a board. The editor sets the board's name, who it is for, its columns (each with one or
/// more statuses of the board's source) and its swimlanes; a status the source no longer has is dropped from its
/// column. Which records the board shows is edited by the source's own driver.
/// </summary>
internal sealed class BoardDisplayDriver : DisplayDriver<Board>
{
    private static readonly LocalizationSource _boardSource = LocalizationSource.Create<BoardDisplayDriver>("Board");
    private static readonly LocalizationSource _whoItIsForSource = LocalizationSource.Create<BoardDisplayDriver>("Who it is for");
    private static readonly LocalizationSource _columnsSource = LocalizationSource.Create<BoardDisplayDriver>("Columns");
    private static readonly LocalizationSource _swimlanesSource = LocalizationSource.Create<BoardDisplayDriver>("Swimlanes");

    private readonly IBoardService _boards;
    private readonly IBoardPins _pins;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardDisplayDriver"/> class.
    /// </summary>
    public BoardDisplayDriver(
        IBoardService boards,
        IBoardPins pins,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<BoardDisplayDriver> stringLocalizer)
    {
        _boards = boards;
        _pins = pins;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(Board board, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = board.Name?.ToLowerInvariant() ?? string.Empty;
        }

        var canManage = User is { } user && await _boards.CanManageAsync(user, board);
        var isPinned = User is { } viewer && (await _pins.GetAsync(viewer)).Contains(board.ItemId, StringComparer.Ordinal);
        var menuName = _boards.GetSource(board.Source)?.MenuName?.Value;

        return Combine(
            View("Board_Fields_SummaryAdmin", board)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("Board_Shared_SummaryAdmin", board)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Shared:5"),
            View("Board_Columns_SummaryAdmin", board)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Columns:5"),
            Initialize<BoardRowViewModel>("Board_Buttons_SummaryAdmin", model =>
            {
                model.Board = board;
                model.CanManage = canManage;
                model.IsPinned = isPinned;
                model.MenuName = menuName;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Actions:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Actions:5"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(Board board, BuildEditorContext context)
    {
        var source = _boards.GetSource(board.Source);

        if (source is null)
        {
            return null;
        }

        var statuses = await source.GetStatusesAsync();
        var model = new BoardViewModel
        {
            Name = board.Name,
            Description = board.Description,
            Order = board.Order,
            SharedWithTeamId = board.SharedWithTeamId,
            SwimlaneField = board.SwimlaneField,
            CanShare = User is { } user && await _boards.CanShareAsync(user, board.Source),
            Statuses = [.. statuses],
            RecordsName = source.DisplayName.Value,
            SwimlaneFields = [.. (await source.GetSwimlaneFieldsAsync()).Select(field => new SelectListItem(field.DisplayName, field.Name, string.Equals(field.Name, board.SwimlaneField, StringComparison.Ordinal)))],
        };

        model.Sharing = !string.IsNullOrEmpty(board.OwnerId) || (context.IsNew && !model.CanShare)
            ? BoardSharing.Personal
            : board.Sharing;

        // A new board starts with the source's columns, which the owner then shapes.
        var columns = board.Columns is { Count: > 0 } || !context.IsNew
            ? board.Columns ?? []
            : [.. await source.GetColumnsAsync()];

        model.Columns = [.. columns.Select(column => new BoardColumnViewModel
        {
            Id = column.Id,
            Name = column.Name,
            StatusIds = [.. column.StatusIds ?? []],
            DefaultStatusId = column.DefaultStatusId,
            Limit = column.Limit,
        })];

        // Every card edits a copy of the same model under the same prefix, so UpdateAsync still binds it once.
        void Populate(BoardViewModel target)
        {
            target.Name = model.Name;
            target.Description = model.Description;
            target.Sharing = model.Sharing;
            target.SharedWithTeamId = model.SharedWithTeamId;
            target.Order = model.Order;
            target.SwimlaneField = model.SwimlaneField;
            target.Columns = model.Columns;
            target.Statuses = model.Statuses;
            target.SwimlaneFields = model.SwimlaneFields;
            target.CanShare = model.CanShare;
            target.RecordsName = model.RecordsName;
        }

        var results = new List<IDisplayResult>
        {
            Initialize<BoardViewModel>("BoardFields_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_boardSource, "10")),
            Initialize<BoardViewModel>("BoardSharing_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_whoItIsForSource, "20")),
            Initialize<BoardViewModel>("BoardColumns_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_columnsSource, "40")),
        };

        if (model.SwimlaneFields.Count > 0)
        {
            results.Add(Initialize<BoardViewModel>("BoardSwimlanes_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_swimlanesSource, "50")));
        }

        return Combine(results);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Board board, UpdateEditorContext context)
    {
        var source = _boards.GetSource(board.Source);

        if (source is null)
        {
            return null;
        }

        var model = new BoardViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var statusIds = (await source.GetStatusesAsync()).Select(status => status.Id).ToHashSet(StringComparer.Ordinal);

        board.Name = model.Name?.Trim();
        board.Description = model.Description;
        board.Order = model.Order;
        board.SwimlaneField = string.IsNullOrWhiteSpace(model.SwimlaneField) ? null : model.SwimlaneField.Trim();

        // Whether the user may share the board is checked by the controller on the board as saved (it must be one they
        // may manage). A team share without a team (the page requires one) keeps the board personal: never wider.
        var sharing = model.Sharing == BoardSharing.Team && string.IsNullOrWhiteSpace(model.SharedWithTeamId)
            ? BoardSharing.Personal
            : model.Sharing;

        switch (sharing)
        {
            case BoardSharing.Team:
                board.OwnerId = null;
                board.SharedWithTeamId = model.SharedWithTeamId;
                break;
            case BoardSharing.Everybody:
                board.OwnerId = null;
                board.SharedWithTeamId = null;
                break;
            default:
                board.OwnerId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
                board.SharedWithTeamId = null;
                break;
        }

        // A blank row (no name, no status) is a column the owner added and left empty; it is dropped.
        board.Columns = [.. (model.Columns ?? [])
            .Where(column => column is not null && (!string.IsNullOrWhiteSpace(column.Name) || (column.StatusIds?.Any(id => !string.IsNullOrWhiteSpace(id)) ?? false)))
            .Select(column => new BoardColumn
            {
                Id = column.Id,
                Name = column.Name?.Trim(),
                StatusIds = [.. Clean(column.StatusIds).Where(statusIds.Contains)],
                DefaultStatusId = string.IsNullOrWhiteSpace(column.DefaultStatusId) || !statusIds.Contains(column.DefaultStatusId) ? null : column.DefaultStatusId,
                Limit = column.Limit,
            })];

        return await EditAsync(board, context);
    }

    private ClaimsPrincipal User
        => _httpContextAccessor.HttpContext?.User;

    private static IEnumerable<string> Clean(IEnumerable<string> values)
        => (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.Ordinal);
}
