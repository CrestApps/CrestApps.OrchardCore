using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.AI.Batches;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Says what a reply, a merge or an approval does to which ticket, before a person allows it.
/// </summary>
internal sealed class TicketCallDescriber : IAIToolCallDescriber
{
    private readonly ITicketService _tickets;
    private readonly IPartyDirectory _parties;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketCallDescriber"/> class.
    /// </summary>
    /// <param name="tickets">The tickets.</param>
    /// <param name="parties">The names of people and businesses.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketCallDescriber(
        ITicketService tickets,
        IPartyDirectory parties,
        IStringLocalizer<TicketCallDescriber> stringLocalizer)
    {
        _tickets = tickets;
        _parties = parties;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        if (toolName == SendTicketRepliesTool.TheName)
        {
            return await DescribeRepliesAsync(arguments, cancellationToken);
        }

        // The access rule let the caller do this to the ticket, and to the one it is merged into.
        if (await FindAsync(arguments, "ticket") is not { } ticket)
        {
            return S["This will be refused: no ticket has the id or number '{0}'.", AIModuleTools.ReadString(arguments, "ticket")];
        }

        return toolName switch
        {
            AddTicketReplyTool.TheName => await DescribeReplyAsync(arguments, ticket, cancellationToken),
            MergeTicketsTool.TheName => await FindAsync(arguments, "intoTicket") is { } into
                ? S["Merge ticket {0} '{1}' into ticket {2} '{3}'. Ticket {0} is closed for good.", NumberOf(ticket), ticket.DisplayText, NumberOf(into), into.DisplayText]
                : S["This will be refused: no ticket has the id or number '{0}'.", AIModuleTools.ReadString(arguments, "intoTicket")],
            DecideTicketApprovalTool.TheName => DescribeDecision(arguments, ticket),
            _ => null,
        };
    }

    private async Task<string> DescribeRepliesAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        if (await AIActionPreviews.ReadPreparedAsync<TicketReplyBatch>(arguments.Services, TicketReplyBatch.Purpose, AIModuleTools.ReadString(arguments, "previewToken"), cancellationToken) is not { } batch)
        {
            return S["This will be refused: the list is not known, was used already or is older than 10 minutes. It has to be prepared again."];
        }

        return AIToolCallText.WithItems(
            S.Plural(batch.Lines.Count, "Send a public reply on 1 ticket. It can't be taken back.", "Send public replies on {0} tickets. They can't be taken back."),
            batch.Lines.Select(line => S["{0} '{1}', to {2}: {3}", line.Number, line.Title, line.Requester ?? S["the requester"], line.Body].Value));
    }

    private async Task<string> DescribeReplyAsync(AIFunctionArguments arguments, ContentItem ticket, CancellationToken cancellationToken)
    {
        if (!AIModuleTools.TryReadBool(arguments, "internal", out var isInternal))
        {
            return null;
        }

        if (isInternal == true)
        {
            return S["Add an internal note to ticket {0} '{1}'. Only staff can read it.", NumberOf(ticket), ticket.DisplayText];
        }

        var requester = await TicketRequesterNames.GetAsync(ticket.GetOrCreate<TicketPart>(), _parties, cancellationToken);

        return requester is null
            ? S["Send a public reply to the requester of ticket {0} '{1}'. It can't be taken back.", NumberOf(ticket), ticket.DisplayText]
            : S["Send {0} a public reply on ticket {1} '{2}'. It can't be taken back.", requester, NumberOf(ticket), ticket.DisplayText];
    }

    private string DescribeDecision(AIFunctionArguments arguments, ContentItem ticket)
    {
        if (!AIModuleTools.TryReadBool(arguments, "approve", out var approve) || approve is null)
        {
            return null;
        }

        if (ticket.GetOrCreate<TicketPart>().Approval?.Current is not { } step)
        {
            return S["This will be refused: ticket {0} waits for no approval.", NumberOf(ticket)];
        }

        return approve.Value
            ? S["Approve the step '{0}' of ticket {1} '{2}', in your name. This can't be undone.", step.Name, NumberOf(ticket), ticket.DisplayText]
            : S["Refuse the step '{0}' of ticket {1} '{2}', in your name. That solves the ticket, and the requester is told. This can't be undone.", step.Name, NumberOf(ticket), ticket.DisplayText];
    }

    private Task<ContentItem> FindAsync(AIFunctionArguments arguments, string name)
        => TicketAITool.FindAsync(_tickets, AIModuleTools.ReadString(arguments, name));

    private static string NumberOf(ContentItem ticket)
        => ticket.GetOrCreate<TicketPart>().Number;
}
