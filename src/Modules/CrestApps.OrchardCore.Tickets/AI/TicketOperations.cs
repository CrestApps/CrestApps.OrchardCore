using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.TimeTracker;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Links a ticket to a Kind:Id record with the requested relationship. Set remove to true to unlink it.
/// </summary>
public sealed class LinkTicketTool : TicketAITool
{
    public const string TheName = "linkTicket";

    public LinkTicketTool()
        : base(""" "ticket": {"type": "string"}, "record": {"type": "string"}, "kind": {"type": "string"}, "remove": {"type": "boolean"}""", "ticket", "record")
    {
    }

    public override string Name => TheName;

    public override string Description => "Links a ticket to a Kind:Id record with the requested relationship. Set remove to true to unlink it.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await services.GetRequiredService<ITicketAccessService>().CanAsync(user, ticket, TicketOperation.Edit, cancellationToken) ||
            !RecordRef.TryParse(Text(arguments, "record"), out var target))
        {
            return "Choose a ticket you can edit and a record.";
        }

        var remove = bool.TryParse(Text(arguments, "remove"), out var flag) && flag;
        var kind = remove ? null : Text(arguments, "kind");
        if (!remove && (kind is null || !await TicketLinkAccess.CanSeeAsync(services, user, target, cancellationToken)))
        {
            return "Choose a relationship and a record you can see.";
        }

        var result = await services.GetRequiredService<ITicketService>().LinkAsync(ticket.ContentItemId, target, kind,
            TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity.Name), cancellationToken);
        return result.Succeeded ? "Ticket links updated." : string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Approves or refuses a pending step as the signed-in approver. Supply a comment explaining the decision.
/// </summary>
public sealed class DecideTicketApprovalTool : TicketAITool
{
    public const string TheName = "decideTicketApproval";

    public DecideTicketApprovalTool()
        : base(""" "ticket": {"type": "string"}, "approve": {"type": "boolean"}, "comment": {"type": "string"}""", "ticket", "approve")
    {
    }

    public override string Name => TheName;

    public override string Description => "Approves or refuses a pending step as the signed-in approver. Supply a comment explaining the decision.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var tickets = services.GetRequiredService<ITicketService>();
        if (Text(arguments, "ticket") is not { } key || (await tickets.GetAsync(key) ?? await tickets.FindByNumberAsync(key)) is not { } ticket ||
            user.FindFirstValue(ClaimTypes.NameIdentifier) is not { } userId ||
            !bool.TryParse(Text(arguments, "approve"), out var approve))
        {
            return "Choose a ticket and supply an approval decision.";
        }

        // The approval service checks the current step and approver. An approver need not have desk access.
        var result = await tickets.DecideApprovalAsync(ticket.ContentItemId, userId, user.Identity.Name, approve, Text(arguments, "comment"), cancellationToken);
        return result.Succeeded ? "Decision recorded." : "The decision could not be recorded. Check the pending step and comment.";
    }
}

/// <summary>
/// Cancels a pending approval with a reason.
/// </summary>
public sealed class CancelTicketApprovalTool : TicketAITool
{
    public const string TheName = "cancelTicketApproval";

    public CancelTicketApprovalTool()
        : base(""" "ticket": {"type": "string"}, "reason": {"type": "string"}""", "ticket", "reason")
    {
    }

    public override string Name => TheName;

    public override string Description => "Cancels a pending approval with a reason.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, TicketsPermissions.CancelTicketApprovals) ||
            await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket || Text(arguments, "reason") is not { } reason)
        {
            return "Choose an available ticket and supply a cancellation reason.";
        }

        var result = await services.GetRequiredService<ITicketService>().CancelApprovalAsync(ticket.ContentItemId, reason,
            TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity.Name), cancellationToken);
        return result.Succeeded ? "Approval cancelled." : string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Logs minutes, starts or stops your timer, or reads the summary. Use action log, start, stop or summary. Supply started in local yyyy-MM-ddTHH:mm time.
/// </summary>
public sealed class LogTicketTimeTool : TicketAITool
{
    public const string TheName = "logTicketTime";

    public LogTicketTimeTool()
        : base(""" "ticket": {"type": "string"}, "action": {"type": "string"}, "minutes": {"type": "integer"}, "started": {"type": "string"}, "note": {"type": "string"}, "billable": {"type": "boolean"}""", "ticket", "action")
    {
    }

    public override string Name => TheName;

    public override string Description => "Logs minutes, starts or stops your timer, or reads the summary. Use action log, start, stop or summary. Supply started in local yyyy-MM-ddTHH:mm time.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await services.GetRequiredService<ITicketAccessService>().CanAsync(user, ticket, TicketOperation.Reply, cancellationToken) ||
            user.FindFirstValue(ClaimTypes.NameIdentifier) is not { } userId)
        {
            return "Ticket unavailable.";
        }

        var time = services.GetRequiredService<TicketTime>();
        var name = user.Identity.Name;
        var action = Text(arguments, "action");
        if (action == "log")
        {
            if (ticket.GetOrCreate<TicketPart>().ClosedUtc.HasValue ||
                !int.TryParse(Text(arguments, "minutes"), out var minutes) || minutes is < 1 or > TicketTimeLog.MaxMinutes)
            {
                return "Choose an open ticket and supply between 1 and 1440 minutes.";
            }

            DateTime? start = null;
            if (Text(arguments, "started") is { } value)
            {
                if (!DateTime.TryParseExact(value, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
                {
                    return "Use yyyy-MM-ddTHH:mm for started.";
                }

                start = await services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(local);
            }

            var billable = true;
            if (arguments.ContainsKey("billable") && !bool.TryParse(Text(arguments, "billable"), out billable))
            {
                return "Use true or false for billable.";
            }

            var result = await time.LogAsync(ticket, new TicketTimeLog
            {
                UserId = userId,
                UserName = name,
                Actor = name,
                Minutes = minutes,
                StartUtc = start,
                Note = Text(arguments, "note"),
                Billable = billable,
            }, cancellationToken);
            if (!result.Succeeded)
            {
                return string.Join(" ", result.Errors);
            }
        }
        else if (action is "start" or "stop")
        {
            var result = action == "start"
                ? await time.StartAsync(ticket, userId, name, name, cancellationToken)
                : await time.StopAsync(ticket.ContentItemId, userId, name, name, cancellationToken);
            if (!result.Succeeded)
            {
                return string.Join(" ", result.Errors);
            }
        }
        else if (action != "summary")
        {
            return "Choose log, start, stop or summary.";
        }

        var summary = await time.SummarizeAsync(ticket, userId, cancellationToken);
        return Json(new
        {
            summary.TotalMinutes,
            summary.NotBilledMinutes,
            workingSince = await AIModuleTools.ToLocalAsync(services.GetRequiredService<ILocalClock>(), summary.WorkingSinceUtc),
        });
    }
}
