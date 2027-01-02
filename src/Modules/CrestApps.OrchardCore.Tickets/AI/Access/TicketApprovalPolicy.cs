using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.AI.Access;

/// <summary>
/// Checks what the approval page of a ticket checks: an approver of one of its steps, or someone who may view the ticket,
/// reads the request, and an approver of the step it waits for decides. An approver needs no access to the ticket's desk.
/// </summary>
internal sealed class TicketApprovalPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly ITicketAccessService _access;
    private readonly ITicketService _tickets;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketApprovalPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The service that tells what a user may do with a ticket.</param>
    /// <param name="tickets">The ticket service.</param>
    public TicketApprovalPolicy(
        IAuthorizationService authorizationService,
        ITicketAccessService access,
        ITicketService tickets)
        : base(authorizationService)
    {
        _access = access;
        _tickets = tickets;
    }

    /// <inheritdoc/>
    public override Permission Permission => AdminPermissions.AccessAdminPanel;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return await TicketAITool.FindAsync(_tickets, TicketToolArguments.Text(context.Arguments, "ticket")) is { } ticket && ticket.GetOrCreate<TicketPart>().Approval is not null
            ? ticket
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return false;
        }

        var approval = record.GetOrCreate<TicketPart>().Approval;
        var userId = context.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (context.ToolName == DecideTicketApprovalTool.TheName)
        {
            return IsApprover(approval.Current, userId);
        }

        return approval.Steps.Any(step => IsApprover(step, userId)) ||
            await _access.CanAsync(context.User, record, TicketOperation.ViewAssigned);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        if (TicketToolArguments.Text(context.Arguments, "ticket") is not { } id)
        {
            return "The ticket argument is required.";
        }

        return context.ToolName == DecideTicketApprovalTool.TheName
            ? $"No ticket with the ID or number '{id}' waits for the current user's approval."
            : $"The current user may read no approval of a ticket with the ID or number '{id}'.";
    }

    private static bool IsApprover(TicketApprovalStep step, string userId)
        => step is not null && !string.IsNullOrEmpty(userId) && step.ApproverIds.Contains(userId, StringComparer.Ordinal);
}
