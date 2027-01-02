using System.Security.Claims;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Merges a ticket into another one about the same thing.
/// </summary>
public sealed class MergeTicketsTool : TicketAITool
{
    public const string TheName = "mergeTickets";

    public MergeTicketsTool()
        : base("""
            "ticket": { "type": "string", "description": "The id or number of the ticket that is merged away. It is closed." },
            "intoTicket": { "type": "string", "description": "The id or number of the ticket that stays open and goes on with the conversation." }
            """, "ticket", "intoTicket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Merges a ticket into another one that asks the same: the first is closed for good and keeps its own replies, its people are added to the other ticket, and its protected information moves there. This can't be undone. Read both tickets first, and keep the one the user names, or else the older one. To only relate two tickets, use linkTicket.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var tickets = arguments.Services.GetRequiredService<ITicketService>();

        if (await FindAsync(arguments) is not { } ticket || await FindAsync(tickets, Text(arguments, "intoTicket")) is not { } into)
        {
            return "Nothing was merged: no ticket has that id or number.";
        }

        var result = await tickets.MergeAsync(ticket.ContentItemId, into.ContentItemId, ActorOf(user), cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was merged: " + string.Join(" ", result.Errors);
        }

        var describer = await TicketDescriber.CreateAsync(arguments.Services, cancellationToken);

        return Json(new
        {
            merged = ticket.GetOrCreate<TicketPart>().Number,
            into = await describer.DescribeAsync(result.Ticket, cancellationToken),
        });
    }
}
