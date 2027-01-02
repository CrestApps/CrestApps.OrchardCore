using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tickets.AI.Access;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI.Batches;

/// <summary>
/// Prepares an exact list of public replies, so that a person is asked about all of them once. It sends nothing:
/// <see cref="SendTicketRepliesTool"/> sends the list with the token it gives.
/// </summary>
internal sealed class PrepareTicketRepliesTool : TicketAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "prepareTicketReplies";

    /// <summary>
    /// Initializes a new instance of the <see cref="PrepareTicketRepliesTool"/> class.
    /// </summary>
    public PrepareTicketRepliesTool()
        : base("""
            "replies": { "type": "array", "minItems": 1, "maxItems": 20, "items": { "type": "object", "properties": {
              "ticket": { "type": "string", "description": "The ticket's id or number." },
              "body": { "type": "string", "description": "The text the requester gets." },
              "setStatusId": { "type": "string", "description": "A status to move the ticket to with the reply, from listTicketOptions." }
            }, "required": ["ticket", "body"], "additionalProperties": false }, "description": "One reply for each ticket." }
            """, "replies")
    {
    }

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Prepares public replies on several tickets, up to 20, and sends nothing. Use it whenever more than one ticket gets a reply: the user is then asked once for the whole list. It returns each reply with its ticket and who gets it, those left out and why, and a previewToken. Show the texts, then call sendTicketReplies with that previewToken.";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (FindUnknownArgument(arguments) is { } unknown)
        {
            return $"Nothing was prepared: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        if (TicketReplyRequest.Read(arguments) is not { Count: > 0 } requests)
        {
            return "Nothing was prepared: replies must be a list of objects with a ticket and a body, and setStatusId when the ticket should move.";
        }

        if (requests.Count > TicketReplyBatch.MaxLines)
        {
            return $"Nothing was prepared: a list has at most {TicketReplyBatch.MaxLines} replies. Prepare the rest as another list.";
        }

        var services = arguments.Services;
        var targets = arguments.GetAuthorizedRecord<TicketReplyTargets>();
        var lines = new List<TicketReplyLine>();
        var leftOut = new List<object>();

        foreach (var request in requests)
        {
            if (targets?.Tickets.GetValueOrDefault(request.Ticket) is not { } ticket)
            {
                leftOut.Add(new { ticket = request.Ticket, why = "the user has no such ticket that they may do this with" });

                continue;
            }

            if (lines.Exists(line => line.TicketId == ticket.ContentItemId))
            {
                leftOut.Add(new { ticket = request.Ticket, why = "the list has a reply on it already" });

                continue;
            }

            var part = ticket.GetOrCreate<TicketPart>();

            lines.Add(new TicketReplyLine(
                ticket.ContentItemId,
                part.Number,
                ticket.DisplayText,
                await TicketRequesterNames.GetAsync(part, services.GetRequiredService<IPartyDirectory>(), cancellationToken),
                request.Body,
                request.StatusId,
                GetFingerprint(ticket)));
        }

        if (lines.Count == 0)
        {
            return Json(new { count = 0, leftOut, message = "Nothing was prepared: no reply can be on the list." });
        }

        var (token, expiresAt) = await AIActionPreviews.PrepareAsync(services, TicketReplyBatch.Purpose, new TicketReplyBatch(lines), cancellationToken);

        return token is null
            ? "Nothing was prepared: the site can't keep lists right now. Reply on the tickets' pages."
            : Json(new
            {
                count = lines.Count,
                replies = lines.Select(line => new { ticket = line.Number, title = line.Title, to = line.Requester, body = line.Body, setStatusId = line.StatusId }),
                leftOut,
                previewToken = token,
                expiresAt,
                message = $"Nothing has been sent yet. Show the user the replies, then call {SendTicketRepliesTool.TheName} with this previewToken: it sends all {lines.Count} after one question.",
            });
    }

    /// <summary>
    /// Sums up what a reply was written for: it changes when somebody writes on the ticket, moves it to another status, or
    /// it gets another requester.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <returns>The fingerprint.</returns>
    internal static string GetFingerprint(ContentItem ticket)
    {
        var part = ticket.GetOrCreate<TicketPart>();

        return AIActionPreviews.Fingerprint(new { part.ReplyCount, part.LastCustomerActivityUtc, part.StatusId, part.MergedIntoId, requester = part.Requester.ToString(), part.RequesterContact?.Email });
    }
}
