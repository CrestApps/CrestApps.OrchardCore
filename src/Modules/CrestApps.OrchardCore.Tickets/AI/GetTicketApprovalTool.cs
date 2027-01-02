using System.Security.Claims;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.AI;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Reads the request and the approval of a ticket.
/// </summary>
public sealed class GetTicketApprovalTool : TicketAITool
{
    public const string TheName = "getTicketApproval";

    public GetTicketApprovalTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number, such as T-1042." }
            """, "ticket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Reads what a ticket asks approval for: the request as it was written, who asked, each step with its approvers and decision, and whether it waits for the signed-in user. Use it before decideTicketApproval. Other approval requests, such as pay runs, are read with getApprovalRequest.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindAsync(arguments) is not { } ticket || ticket.GetOrCreate<TicketPart>().Approval is null)
        {
            return "No ticket with an approval has that id or number.";
        }

        return Json(await TicketApprovalDescriber.DescribeAsync(arguments.Services, ticket, user?.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken));
    }
}
