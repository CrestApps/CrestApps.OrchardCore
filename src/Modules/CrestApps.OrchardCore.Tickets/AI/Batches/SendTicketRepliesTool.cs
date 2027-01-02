using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.AI.Access;
using CrestApps.OrchardCore.Tickets.Core.Api;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI.Batches;

/// <summary>
/// Sends the replies a person was asked about as one list. A ticket somebody wrote on or moved since is left out and
/// reported, and the other replies go out.
/// </summary>
internal sealed class SendTicketRepliesTool : TicketAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "sendTicketReplies";

    /// <summary>
    /// Initializes a new instance of the <see cref="SendTicketRepliesTool"/> class.
    /// </summary>
    public SendTicketRepliesTool()
        : base("""
            "previewToken": { "type": "string", "description": "The token of the list, from prepareTicketReplies." }
            """, "previewToken")
    {
    }

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sends the public replies prepareTicketReplies listed, as the user, after one question for the whole list. Each requester is e-mailed theirs. A ticket that changed since is left out. The token works once.";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (FindUnknownArgument(arguments) is { } unknown)
        {
            return $"Nothing was sent: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        var services = arguments.Services;
        var (batch, problem) = await AIActionPreviews.TakePreparedAsync<TicketReplyBatch>(services, TicketReplyBatch.Purpose, Text(arguments, "previewToken"), "Nothing was sent", PrepareTicketRepliesTool.TheName, cancellationToken);

        if (batch is null)
        {
            return problem;
        }

        var targets = arguments.GetAuthorizedRecord<TicketReplyTargets>();
        var sent = new List<object>();
        var leftOut = new List<object>();

        foreach (var line in batch.Lines)
        {
            var why = targets?.Tickets.ContainsKey(line.TicketId) == true
                ? await SendAsync(services, line, user, cancellationToken)
                : "the user may no longer do this with it";

            if (why is null)
            {
                sent.Add(new { ticket = line.Number, to = line.Requester });
            }
            else
            {
                leftOut.Add(new { ticket = line.Number, title = line.Title, why });
            }
        }

        return Json(new
        {
            asked = batch.Lines.Count,
            sent = sent.Count,
            replies = sent,
            leftOut,
            message = leftOut.Count == 0
                ? $"All {sent.Count} replies were sent."
                : $"{sent.Count} of {batch.Lines.Count} replies were sent. Tell the user which ones are in leftOut and why. Read those tickets again before you prepare other replies for them.",
        });
    }

    // Each reply is a unit of work of its own: one that is refused keeps none of the others back.
    private static async Task<string> SendAsync(IServiceProvider services, TicketReplyLine line, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        try
        {
            return await UnitOfWork.RunAsync(services, async scoped =>
            {
                var tickets = scoped.GetRequiredService<ITicketService>();

                if (await tickets.GetAsync(line.TicketId) is not { } ticket)
                {
                    return "it was deleted";
                }

                if (PrepareTicketRepliesTool.GetFingerprint(ticket) != line.Fingerprint)
                {
                    return "somebody wrote on it or changed it since the list was shown";
                }

                var result = await tickets.ReplyAsync(line.TicketId, new TicketReply
                {
                    Body = line.Body,
                    Author = CallerOf(user),
                    AuthorName = user?.Identity?.Name,
                    Channel = TicketsConstants.Channels.Agent,
                    SetStatusId = line.StatusId,
                }, cancellationToken);

                return result.Succeeded
                    ? null
                    : string.Join(" ", result.Errors);
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetService<ILogger<SendTicketRepliesTool>>()?.LogError(exception, "An AI tool could not finish the reply on ticket '{TicketId}' of a prepared list.", line.TicketId);

            return "it stopped with an error, so look at its page to see whether the reply was sent";
        }
    }
}
