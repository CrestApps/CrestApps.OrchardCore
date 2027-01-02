using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Changes a ticket's status, priority, category, desk, team, assignee or planning.
/// </summary>
public sealed class UpdateTicketTool : TicketAITool
{
    public const string TheName = "updateTicket";

    /// <summary>
    /// The arguments that need the permission to edit the ticket.
    /// </summary>
    internal static readonly string[] EditArguments = ["statusId", "priorityId", "categoryId", "deskId", "impact", "urgency", "billingType", "estimatedStart", "estimatedMinutes", "agreementId"];

    /// <summary>
    /// The arguments that need the permission to assign the ticket.
    /// </summary>
    internal static readonly string[] AssignArguments = ["teamId", "assigneeId"];

    public UpdateTicketTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number." },
            "statusId": { "type": "string", "description": "The new status, from listTicketOptions." },
            "priorityId": { "type": "string", "description": "The new priority, from listTicketOptions." },
            "deskId": { "type": "string", "description": "The desk to move the ticket to, from listTicketOptions. Its team and assignee stay unless you change them too." },
            "teamId": { "type": "string", "description": "The new team; an empty text clears it." },
            "assigneeId": { "type": "string", "description": "The user to assign it to; an empty text unassigns it." },
            "categoryId": { "type": "string", "description": "The new category, from listTicketOptions; an empty text clears it. Only the category changes." },
            "impact": { "type": "string", "enum": ["Low", "Medium", "High", ""], "description": "How much of the business it touches; an empty text clears it. With the urgency it sets the priority when the desk has a priority matrix and no priorityId is given." },
            "urgency": { "type": "string", "enum": ["Low", "Medium", "High", ""], "description": "How soon it must be dealt with; an empty text clears it." },
            "billingType": { "type": "string", "enum": ["Billable", "NotBillable", "Agreement", "NoCharge", ""], "description": "How the work is charged; an empty text clears it." },
            "estimatedStart": { "type": "string", "description": "When work is planned to start, as a local date and time (yyyy-MM-ddTHH:mm); an empty text clears it." },
            "estimatedMinutes": { "type": "integer", "description": "How long the work should take, in minutes; 0 clears it." },
            "agreementId": { "type": "string", "description": "The account's agreement the ticket works under; an empty text clears it." }
            """, "ticket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Changes a ticket: its status, priority, category, desk, team, assignee, or its planning (impact, urgency, billing type, planned start, estimated time and agreement). Values left out stay as they are. Assign people and teams by id.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (FindUnknownArgument(arguments) is { } unknown)
        {
            return $"Nothing changed: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        if (await FindAsync(arguments) is not { } ticket)
        {
            return "No ticket has that id or number.";
        }

        if (!TicketToolArguments.HasAny(arguments, EditArguments.Concat(AssignArguments)))
        {
            return "Nothing changed: give at least one value to change.";
        }

        var update = new TicketUpdate
        {
            StatusId = Text(arguments, "statusId"),
            PriorityId = Text(arguments, "priorityId"),
            DeskId = Text(arguments, "deskId"),
            TeamId = TicketToolArguments.TextOrEmpty(arguments, "teamId"),
            AssigneeId = TicketToolArguments.TextOrEmpty(arguments, "assigneeId"),
            CategoryId = TicketToolArguments.TextOrEmpty(arguments, "categoryId"),
            AgreementId = TicketToolArguments.TextOrEmpty(arguments, "agreementId"),
        };

        if (await ReadPlanningAsync(arguments, ticket.GetOrCreate<TicketPart>(), update) is { } problem)
        {
            return "Nothing changed: " + problem;
        }

        var result = await arguments.Services.GetRequiredService<ITicketService>().UpdateAsync(ticket.ContentItemId, update, ActorOf(user), cancellationToken);

        return result.Succeeded
            ? await DescribeAsync(arguments.Services, result.Ticket ?? ticket, cancellationToken)
            : "Nothing changed: " + string.Join(" ", result.Errors);
    }

    // Reads the planning values into the update. The update clears a value only when it replaces them all, so the ones
    // the call leaves out are then given as the ticket has them.
    private static async Task<string> ReadPlanningAsync(AIFunctionArguments arguments, TicketPart part, TicketUpdate update)
    {
        if (!TryReadChoice<TicketLevel>(arguments, "impact", out var impact, out var clearsImpact)
            || !TryReadChoice<TicketLevel>(arguments, "urgency", out var urgency, out var clearsUrgency))
        {
            return "impact and urgency must be Low, Medium or High.";
        }

        if (!TryReadChoice<TicketBillingType>(arguments, "billingType", out var billingType, out var clearsBillingType))
        {
            return "billingType must be Billable, NotBillable, Agreement or NoCharge.";
        }

        var (isValidStart, startUtc) = await TicketToolArguments.ReadLocalTimeAsync(arguments, "estimatedStart");

        if (!isValidStart)
        {
            return "give estimatedStart as a local date and time, such as 2026-12-07T13:00.";
        }

        if (!AIModuleTools.TryReadInt(arguments, "estimatedMinutes", out var minutes) || minutes < 0)
        {
            return "estimatedMinutes must be a whole number of minutes, or 0 to clear it.";
        }

        var hasStart = TicketToolArguments.HasAny(arguments, ["estimatedStart"]);

        update.SetPlanning = clearsImpact || clearsUrgency || clearsBillingType;
        update.SetEstimate = hasStart || minutes is not null;
        update.Impact = update.SetPlanning && !clearsImpact ? impact ?? part.Impact : impact;
        update.Urgency = update.SetPlanning && !clearsUrgency ? urgency ?? part.Urgency : urgency;
        update.BillingType = update.SetPlanning && !clearsBillingType ? billingType ?? part.BillingType : billingType;
        update.EstimatedStartUtc = hasStart ? startUtc : part.EstimatedStartUtc;
        update.EstimatedMinutes = minutes is null ? part.EstimatedMinutes : minutes == 0 ? null : minutes;

        return null;
    }

    private static bool TryReadChoice<T>(AIFunctionArguments arguments, string name, out T? value, out bool clears)
        where T : struct, Enum
    {
        var text = TicketToolArguments.TextOrEmpty(arguments, name);

        value = null;
        clears = text?.Length == 0;

        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!Enum.TryParse<T>(text, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            return false;
        }

        value = parsed;

        return true;
    }
}
