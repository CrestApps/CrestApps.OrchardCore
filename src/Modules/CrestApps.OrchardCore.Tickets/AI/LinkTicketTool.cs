using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Links a ticket to another ticket or record, or removes the link.
/// </summary>
public sealed class LinkTicketTool : TicketAITool
{
    public const string TheName = "linkTicket";

    private static readonly string[] _kinds =
    [
        TicketLinkKinds.Related,
        TicketLinkKinds.Parent,
        TicketLinkKinds.Child,
        TicketLinkKinds.Duplicate,
        TicketLinkKinds.FollowUpOf,
        TicketLinkKinds.Problem,
    ];

    public LinkTicketTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number." },
            "record": { "type": "string", "description": "The record as Kind:Id, such as Ticket:T-50 or Order:4x7. A ticket may be given by its number." },
            "relation": { "type": "string", "enum": ["Related", "Parent", "Child", "Duplicate", "FollowUpOf", "Problem"], "description": "What the record is to the ticket: related (the default), its parent, its child, the ticket it duplicates, the closed ticket it follows up, or the problem behind it. Solving a problem solves the tickets linked to it." },
            "remove": { "type": "boolean", "description": "True to remove the link instead." }
            """, "ticket", "record")
    {
    }

    public override string Name => TheName;

    public override string Description => "Links a ticket to another ticket or to a record such as an order or an asset, changes how they relate, or removes the link. A link closes neither ticket; to close a duplicate, use mergeTickets.";

    /// <summary>
    /// Reads the record a call names. A ticket named by its number is given by its id.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="tickets">The ticket service.</param>
    /// <returns>The record, or an empty one when the call names none or the ticket doesn't exist.</returns>
    internal static async Task<RecordRef> ReadRecordAsync(AIFunctionArguments arguments, ITicketService tickets)
    {
        if (!RecordRef.TryParse(Text(arguments, "record"), out var record))
        {
            return default;
        }

        if (!string.Equals(record.Kind, TicketsConstants.RecordKind, StringComparison.OrdinalIgnoreCase))
        {
            return record;
        }

        return await FindAsync(tickets, record.Id) is { } ticket ? new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId) : default;
    }

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;

        if (FindUnknownArgument(arguments) is { } unknown)
        {
            return $"Nothing changed: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        var tickets = services.GetRequiredService<ITicketService>();

        if (!AIModuleTools.TryReadBool(arguments, "remove", out var remove))
        {
            return "Nothing changed: remove must be true or false.";
        }

        var given = Text(arguments, "relation") ?? TicketLinkKinds.Related;
        var relation = _kinds.FirstOrDefault(kind => string.Equals(kind, given, StringComparison.OrdinalIgnoreCase));

        if (relation is null)
        {
            return $"Nothing changed: relation must be {string.Join(", ", _kinds)}.";
        }

        if (await FindAsync(arguments) is not { } ticket)
        {
            return "No ticket has that id or number.";
        }

        var record = await ReadRecordAsync(arguments, tickets);

        if (record.IsEmpty)
        {
            return "Nothing changed: give record as Kind:Id, such as Ticket:T-50.";
        }

        // The stored kind is the one its module registers, so "order:4x7" is the same link as "Order:4x7".
        if (services.GetService<IRecordDirectory>()?.GetSource(record.Kind) is { } source)
        {
            record = new RecordRef(source.Kind, record.Id);
        }

        var result = await tickets.LinkAsync(ticket.ContentItemId, record, remove == true ? null : relation, ActorOf(user), cancellationToken);

        return result.Succeeded
            ? await DescribeAsync(services, result.Ticket ?? ticket, cancellationToken)
            : "Nothing changed: " + string.Join(" ", result.Errors);
    }
}
