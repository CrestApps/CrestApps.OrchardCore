using System.Security.Claims;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI;

internal sealed class GetTicketBoardTool : TicketAITool
{
    public const string TheName = "getTicketBoard";

    public GetTicketBoardTool()
        : base(""" "id":{"type":"string"}""")
    {
    }

    public override string Name => TheName;

    public override string Description => "Lists boards you can open. Supply an id to see the columns and visible cards.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var boards = arguments.Services.GetRequiredService<ITicketBoardService>();
        if (Text(arguments, "id") is not { } id)
        {
            if ((await arguments.Services.GetRequiredService<ITicketAccessService>().GetViewScopesAsync(user, cancellationToken)).Count == 0)
            {
                return "No boards are available.";
            }

            return Json((await boards.ListVisibleAsync(user, cancellationToken)).Select(board => new { id = board.ItemId, board.Name }));
        }

        if (await boards.FindVisibleAsync(user, id, cancellationToken) is not { } board)
        {
            return "Board unavailable.";
        }

        var now = arguments.Services.GetRequiredService<IClock>().UtcNow;
        var columns = await boards.LoadAsync(user, board, cancellationToken: cancellationToken);
        return Json(new
        {
            id,
            board.Name,
            columns = columns.Select(column => new
            {
                column.Column.Id,
                column.Column.Name,
                column.Column.Limit,
                column.Total,
                cards = column.Tickets.Select(ticket =>
                {
                    var part = ticket.GetOrCreate<TicketPart>();
                    return new { part.Number, subject = ticket.DisplayText, part.StatusId, part.AssigneeId, overdue = part.NextDueUtc <= now };
                }),
            }),
        });
    }
}
