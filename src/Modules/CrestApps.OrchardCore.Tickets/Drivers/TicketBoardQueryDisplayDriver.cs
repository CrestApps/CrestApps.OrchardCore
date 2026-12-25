using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Tickets.Boards;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Drivers;

/// <summary>
/// The "Which Tickets It Shows" card of a board of tickets: its desks, teams, ticket types, assignee and card order,
/// kept as the board's filter. The board's columns decide the statuses.
/// </summary>
internal sealed class TicketBoardQueryDisplayDriver : DisplayDriver<Board>
{
    private static readonly LocalizationSource _whichTicketsItShowsSource = LocalizationSource.Create<TicketBoardQueryDisplayDriver>("Which tickets it shows");

    private readonly ICatalog<TicketDesk> _desks;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardQueryDisplayDriver"/> class.
    /// </summary>
    /// <param name="desks">The desks.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketBoardQueryDisplayDriver(
        ICatalog<TicketDesk> desks,
        IContentDefinitionManager contentDefinitionManager,
        IStringLocalizer<TicketBoardQueryDisplayDriver> stringLocalizer)
    {
        _desks = desks;
        _contentDefinitionManager = contentDefinitionManager;
        S = stringLocalizer;
        Prefix = "TicketBoardQuery";
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(Board board, BuildEditorContext context)
    {
        if (!IsTicketBoard(board))
        {
            return null;
        }

        var query = TicketBoardSource.TicketQueryOf(board);
        var desks = (await _desks.GetAllAsync()).OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition.Name == TicketsConstants.PartName))
            .OrderBy(type => type.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return Initialize<TicketBoardQueryViewModel>("TicketBoardQuery_Edit", model =>
        {
            model.DeskIds = [.. query.DeskIds ?? []];
            model.TeamIds = [.. query.TeamIds ?? []];
            model.ContentTypes = [.. query.ContentTypes ?? []];
            model.Assignee = query.Assignee;
            model.Sort = query.Sort;
            model.Desks = [.. desks.Select(desk => new SelectListItem(desk.Name, desk.ItemId, model.DeskIds.Contains(desk.ItemId)))];
            model.Types = [.. types.Select(type => new SelectListItem(type.DisplayName, type.Name, model.ContentTypes.Contains(type.Name)))];
        }).Location(l => l.Zone("Content", "1").Card(_whichTicketsItShowsSource, "30"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Board board, UpdateEditorContext context)
    {
        if (!IsTicketBoard(board))
        {
            return null;
        }

        var model = new TicketBoardQueryViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        board.Filter = TicketBoardSource.FilterOf(new TicketQuery
        {
            DeskIds = [.. Clean(model.DeskIds)],
            TeamIds = [.. Clean(model.TeamIds)],
            ContentTypes = [.. Clean(model.ContentTypes)],
            Assignee = string.IsNullOrWhiteSpace(model.Assignee) ? null : model.Assignee,
            Sort = model.Sort,
        });

        return await EditAsync(board, context);
    }

    private static bool IsTicketBoard(Board board)
        => string.Equals(board?.Source, TicketBoardSource.SourceKind, StringComparison.Ordinal);

    private static IEnumerable<string> Clean(IEnumerable<string> values)
        => (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.Ordinal);
}
