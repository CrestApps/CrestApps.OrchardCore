using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Tickets.Boards;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Tickets.Controllers;

/// <summary>
/// The addresses ticket boards had before they moved to Boards. Each sends the browser on to the same page of Boards,
/// so bookmarks and links keep working; a form post keeps its method and body.
/// </summary>
[Admin]
public sealed class TicketBoardsController : Controller
{
    private const string BoardsController = "Boards";

    /// <summary>
    /// The ticket boards: Boards, narrowed to the boards of tickets.
    /// </summary>
    /// <returns>A permanent redirect.</returns>
    [Admin("tickets/boards", "TicketBoardsIndex")]
    public IActionResult Index()
        => RedirectToActionPermanent("Index", BoardsController, new { area = BoardsConstants.Features.Boards, source = TicketBoardSource.SourceKind });

    /// <summary>
    /// A new ticket board.
    /// </summary>
    /// <returns>A permanent redirect.</returns>
    [Admin("tickets/boards/create", "TicketBoardsCreate")]
    public IActionResult Create()
        => RedirectToActionPermanent("Create", BoardsController, new { area = BoardsConstants.Features.Boards, source = TicketBoardSource.SourceKind });

    /// <summary>
    /// A ticket board's editor.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>A permanent redirect.</returns>
    [Admin("tickets/boards/edit/{id}", "TicketBoardsEdit")]
    public IActionResult Edit(string id)
        => RedirectToActionPermanent("Edit", BoardsController, new { area = BoardsConstants.Features.Boards, id });

    /// <summary>
    /// Deletes a ticket board.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>A permanent redirect that keeps the post.</returns>
    [HttpPost]
    [Admin("tickets/boards/delete/{id}", "TicketBoardsDelete")]
    public IActionResult Delete(string id)
        => RedirectToActionPermanentPreserveMethod("Delete", BoardsController, new { area = BoardsConstants.Features.Boards, id });

    /// <summary>
    /// A ticket board.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>A permanent redirect.</returns>
    [Admin("tickets/board/{id}", "TicketBoardsDisplay")]
    public IActionResult Display(string id)
        => RedirectToActionPermanent("Display", BoardsController, new { area = BoardsConstants.Features.Boards, id });

    /// <summary>
    /// Pins a ticket board to the user's menu, or unpins it.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>A permanent redirect that keeps the post.</returns>
    [HttpPost]
    [Admin("tickets/board/{id}/pin", "TicketBoardsPin")]
    public IActionResult Pin(string id)
        => RedirectToActionPermanentPreserveMethod("Pin", BoardsController, new { area = BoardsConstants.Features.Boards, id });

    /// <summary>
    /// A ticket board's columns and cards.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <param name="q">The text to find.</param>
    /// <param name="assignee">Whose tickets to show.</param>
    /// <returns>A permanent redirect.</returns>
    [Admin("tickets/board/{id}/data", "TicketBoardsData")]
    public IActionResult Data(string id, string q = null, string assignee = null)
        => RedirectToActionPermanent("Data", BoardsController, new { area = BoardsConstants.Features.Boards, id, q, assignee });

    /// <summary>
    /// Moves a card on a ticket board.
    /// </summary>
    /// <param name="id">The board.</param>
    /// <returns>A permanent redirect that keeps the post.</returns>
    [HttpPost]
    [Admin("tickets/board/{id}/move", "TicketBoardsMove")]
    public IActionResult Move(string id)
        => RedirectToActionPermanentPreserveMethod("Move", BoardsController, new { area = BoardsConstants.Features.Boards, id });
}
