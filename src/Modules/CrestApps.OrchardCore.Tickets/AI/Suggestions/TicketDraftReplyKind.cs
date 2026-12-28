using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// A draft reply to the customer, in their language and the tone asked for, from the public messages and the sources the
/// customer may read, each cited. It is never sent: the agent checks it in the reply box and sends it.
/// </summary>
public sealed class TicketDraftReplyKind : TicketSuggestionKind
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "TicketDraftReply";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TicketDraftReplyKind>("Draft reply");

    private readonly TicketAIReader _reader;
    private readonly IEnumerable<ITicketAISourceProvider> _sources;
    private readonly IAISuggestionService _suggestions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketDraftReplyKind"/> class.
    /// </summary>
    public TicketDraftReplyKind(TicketAIReader reader, IEnumerable<ITicketAISourceProvider> sources, IAISuggestionService suggestions, IStringLocalizer<TicketDraftReplyKind> stringLocalizer)
    {
        _reader = reader;
        _sources = sources;
        _suggestions = suggestions;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public override string ToolDescription => "Drafts a reply to the customer of a ticket, citing the articles and solved tickets it used. The draft is never sent.";

    /// <inheritdoc/>
    public override string ToolParameters
        => """
            "tone": { "type": "string", "description": "friendly or formal. Defaults to friendly." },
            "language": { "type": "string", "description": "The language of the reply as an ISO 639-1 code, such as en or es. Defaults to the customer's." }
            """;

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await _reader.CanAskAsync(context, TicketOperation.Reply, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _reader.FindAsync(context.SubjectId, context.User, TicketOperation.Reply, cancellationToken) is not { } ticket)
        {
            return AISuggestionResult.Fail(S["The ticket doesn't exist, or you may not reply to it."]);
        }

        if (await _reader.ModelAsync(ticket, cancellationToken) is not { } model)
        {
            return AISuggestionResult.Fail(S["This ticket's desk has no AI assistant."]);
        }

        var viewer = await _reader.ViewerAsync(context.User, ticket, cancellationToken);
        var read = await _reader.ReadAsync(ticket, cancellationToken: cancellationToken);

        // The customer reads the reply: only what they may read is used.
        var sources = await TicketAISources.FindAsync(_sources, ticket, context.User, viewer, read, customerFacing: true, cancellationToken);
        var tone = context.Values.TryGetValue("tone", out var chosenTone) && chosenTone is "formal" ? "formal" : "friendly";
        var language = context.Values.TryGetValue("language", out var chosenLanguage) && !string.IsNullOrWhiteSpace(chosenLanguage) ? chosenLanguage.Trim().ToLowerInvariant() : null;

        var request = new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            UserId = viewer.UserId,
            Model = model,
            TemplateId = TicketAIComposer.ReplyTemplate,
            Input = TicketAIComposer.ReplyInput(viewer, read, sources, tone, language),
            Read = answer => TicketAIComposer.ReadReply(answer, sources, language, S["The AI model wrote no reply. Try again."]),
        };

        request.Arguments["Tone"] = tone;
        request.Arguments["Language"] = language ?? string.Empty;
        request.Arguments["ReplyFormRule"] = TicketAssistant.ReplyFormRule;

        foreach (var source in sources)
        {
            request.Sources.Add(source.Record);
        }

        return await _suggestions.SuggestAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await _reader.FindAsync(suggestion.Subject.Id, user, TicketOperation.Reply, cancellationToken) is null)
        {
            return AISuggestionApplyResult.Fail(S["The ticket doesn't exist, or you may not reply to it."]);
        }

        // The reply box opens with the draft; the agent sends it.
        var route = TicketRoute(suggestion.Subject.Id);
        route["aiDraft"] = suggestion.ItemId;

        return new AISuggestionApplyResult
        {
            Route = route,
            Result = new JsonObject { ["text"] = text ?? suggestion.Text, ["sent"] = false },
        };
    }
}
