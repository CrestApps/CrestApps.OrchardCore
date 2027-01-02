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

    /// <summary>
    /// The arguments whose kept value a call can empty.
    /// </summary>
    private static readonly string[] _clearable = ["teamId", "assigneeId", "categoryId", "impact", "urgency", "billingType", "estimatedStart", "estimatedMinutes", "agreementId"];

    public UpdateTicketTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number." },
            "statusId": { "type": "string", "description": "The new status, from listTicketOptions." },
            "priorityId": { "type": "string", "description": "The new priority, from listTicketOptions." },
            "deskId": { "type": "string", "description": "The desk to move the ticket to, from listTicketOptions. Its team and assignee stay unless you change them too." },
            "teamId": { "type": "string", "description": "The new team." },
            "assigneeId": { "type": "string", "description": "The user to assign it to." },
            "categoryId": { "type": "string", "description": "The new category, from listTicketOptions. Only the category changes." },
            "impact": { "type": "string", "enum": ["Low", "Medium", "High"], "description": "How much of the business it touches. With the urgency it sets the priority when the desk has a priority matrix and no priorityId is given." },
            "urgency": { "type": "string", "enum": ["Low", "Medium", "High"], "description": "How soon it must be dealt with." },
            "billingType": { "type": "string", "enum": ["Billable", "NotBillable", "Agreement", "NoCharge"], "description": "How the work is charged." },
            "estimatedStart": { "type": "string", "description": "When work is planned to start, as a local date and time (yyyy-MM-ddTHH:mm)." },
            "estimatedMinutes": { "type": "integer", "description": "How long the work should take, in minutes." },
            "agreementId": { "type": "string", "description": "The account's agreement the ticket works under." },
            "clear": { "type": "array", "items": { "type": "string", "enum": ["teamId", "assigneeId", "categoryId", "impact", "urgency", "billingType", "estimatedStart", "estimatedMinutes", "agreementId"] }, "description": "The values to empty, such as assigneeId to unassign the ticket. Only give this when the user asked for it." }
            """, "ticket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Changes a ticket: its status, priority, category, desk, team, assignee, or its planning (impact, urgency, billing type, planned start, estimated time and agreement). Values left out stay as they are. Assign people and teams by id.";

    /// <summary>
    /// Whether the call gives any of the arguments a value or empties one of them.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="names">The arguments' names.</param>
    /// <returns><see langword="true"/> when the call changes one of them.</returns>
    internal static bool Changes(AIFunctionArguments arguments, string[] names)
        => names.Any(name => HasValue(arguments, name)) || TicketToolArguments.Words(arguments, "clear").Intersect(names, StringComparer.Ordinal).Any();

    // Models also send 0 for a number of minutes they don't use.
    private static bool HasValue(AIFunctionArguments arguments, string name)
        => TicketToolArguments.HasAny(arguments, [name]) &&
            (name != "estimatedMinutes" || !AIModuleTools.TryReadInt(arguments, name, out var minutes) || minutes != 0);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (FindUnknownArgument(arguments) is { } unknown)
        {
            return $"Nothing changed: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        var clear = TicketToolArguments.Words(arguments, "clear").ToHashSet(StringComparer.Ordinal);

        if (clear.FirstOrDefault(name => !_clearable.Contains(name, StringComparer.Ordinal)) is { } other)
        {
            return $"Nothing changed: clear can't empty '{other}'. It takes {string.Join(", ", _clearable)}.";
        }

        if (clear.FirstOrDefault(name => HasValue(arguments, name)) is { } both)
        {
            return $"Nothing changed: {both} is given a value and is in clear too. Give one of them.";
        }

        if (await FindAsync(arguments) is not { } ticket)
        {
            return "No ticket has that id or number.";
        }

        if (!Changes(arguments, [.. EditArguments, .. AssignArguments]))
        {
            return "Nothing changed: give at least one value to change.";
        }

        var update = new TicketUpdate
        {
            StatusId = Text(arguments, "statusId"),
            PriorityId = Text(arguments, "priorityId"),
            DeskId = Text(arguments, "deskId"),
            TeamId = TextOrCleared("teamId"),
            AssigneeId = TextOrCleared("assigneeId"),
            CategoryId = TextOrCleared("categoryId"),
            AgreementId = TextOrCleared("agreementId"),
        };

        if (await ReadPlanningAsync(arguments, clear, ticket.GetOrCreate<TicketPart>(), update) is { } problem)
        {
            return "Nothing changed: " + problem;
        }

        var result = await arguments.Services.GetRequiredService<ITicketService>().UpdateAsync(ticket.ContentItemId, update, ActorOf(user), cancellationToken);

        return result.Succeeded
            ? await DescribeAsync(arguments.Services, result.Ticket ?? ticket, cancellationToken)
            : "Nothing changed: " + string.Join(" ", result.Errors);

        // The ticket service takes an empty text for a value to clear.
        string TextOrCleared(string name) => clear.Contains(name) ? string.Empty : Text(arguments, name);
    }

    // Reads the planning values into the update. The update clears a value only when it replaces them all, so the ones
    // the call leaves out are then given as the ticket has them.
    private static async Task<string> ReadPlanningAsync(AIFunctionArguments arguments, HashSet<string> clear, TicketPart part, TicketUpdate update)
    {
        if (!TryReadChoice<TicketLevel>(arguments, "impact", out var impact) || !TryReadChoice<TicketLevel>(arguments, "urgency", out var urgency))
        {
            return "impact and urgency must be Low, Medium or High.";
        }

        if (!TryReadChoice<TicketBillingType>(arguments, "billingType", out var billingType))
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
            return "estimatedMinutes must be a whole number of minutes, at least 1. To empty it, name it in clear.";
        }

        minutes = minutes == 0 ? null : minutes;
        update.SetPlanning = clear.Overlaps(["impact", "urgency", "billingType"]);
        update.SetEstimate = startUtc is not null || minutes is not null || clear.Overlaps(["estimatedStart", "estimatedMinutes"]);
        update.Impact = update.SetPlanning && !clear.Contains("impact") ? impact ?? part.Impact : impact;
        update.Urgency = update.SetPlanning && !clear.Contains("urgency") ? urgency ?? part.Urgency : urgency;
        update.BillingType = update.SetPlanning && !clear.Contains("billingType") ? billingType ?? part.BillingType : billingType;
        update.EstimatedStartUtc = clear.Contains("estimatedStart") ? null : startUtc ?? part.EstimatedStartUtc;
        update.EstimatedMinutes = clear.Contains("estimatedMinutes") ? null : minutes ?? part.EstimatedMinutes;

        return null;
    }

    private static bool TryReadChoice<T>(AIFunctionArguments arguments, string name, out T? value)
        where T : struct, Enum
    {
        value = null;

        if (Text(arguments, name) is not { } text)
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
