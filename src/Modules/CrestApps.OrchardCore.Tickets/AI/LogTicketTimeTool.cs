using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.TimeTracker;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Logs time the signed-in user spent on a ticket.
/// </summary>
public sealed class LogTicketTimeTool : TicketAITool
{
    public const string TheName = "logTicketTime";

    public LogTicketTimeTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number." },
            "minutes": { "type": "integer", "description": "How long the work took, from 1 to 1440 minutes." },
            "started": { "type": "string", "description": "When it began, as a local date and time (yyyy-MM-ddTHH:mm). Left out, the work ended just now." },
            "note": { "type": "string", "description": "What was done." },
            "billable": { "type": "boolean", "description": "False when the work isn't billed. True by default." }
            """, "ticket", "minutes")
    {
    }

    public override string Name => TheName;

    public override string Description => "Logs time the signed-in user spent on a ticket, in their own time record, and returns the ticket's time so far. It logs nobody else's time and can't take it back: a mistake is corrected on the time pages.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;

        if (FindUnknownArgument(arguments) is { } unknown)
        {
            return $"Nothing was logged: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        if (user?.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId)
        {
            return "Nothing was logged: time is logged for a signed-in user.";
        }

        if (await FindAsync(arguments) is not { } ticket)
        {
            return "No ticket has that id or number.";
        }

        if (ticket.GetOrCreate<TicketPart>().ClosedUtc.HasValue)
        {
            return "Nothing was logged: the ticket is closed.";
        }

        if (!AIModuleTools.TryReadInt(arguments, "minutes", out var minutes) || minutes is null)
        {
            return "Nothing was logged: give minutes as a whole number.";
        }

        if (!AIModuleTools.TryReadBool(arguments, "billable", out var billable))
        {
            return "Nothing was logged: billable must be true or false.";
        }

        var (isValidStart, startUtc) = await TicketToolArguments.ReadLocalTimeAsync(arguments, "started");

        if (!isValidStart)
        {
            return "Nothing was logged: give started as a local date and time, such as 2026-12-07T09:30.";
        }

        var time = services.GetRequiredService<TicketTime>();
        var result = await time.LogAsync(
            ticket,
            new TicketTimeLog
            {
                UserId = userId,
                UserName = await TicketTimeUserName.GetAsync(services, user, cancellationToken),
                Actor = user.Identity?.Name,
                Minutes = minutes.Value,
                StartUtc = startUtc,
                Note = Text(arguments, "note"),
                Billable = billable ?? true,
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was logged: " + string.Join(" ", result.Errors);
        }

        var describer = await TicketDescriber.CreateAsync(services, cancellationToken);
        var summary = await time.SummarizeAsync(ticket, userId, cancellationToken);

        return Json(new
        {
            ticket = ticket.GetOrCreate<TicketPart>().Number,
            loggedMinutes = minutes,
            started = await describer.ToLocalAsync(result.Entry?.StartUtc),
            ticketTotalMinutes = summary.TotalMinutes,
            ticketNotBilledMinutes = summary.NotBilledMinutes,
        });
    }
}
