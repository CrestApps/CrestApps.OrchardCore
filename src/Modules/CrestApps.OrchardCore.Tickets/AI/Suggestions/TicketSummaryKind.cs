using System.Security.Claims;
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
/// A ticket summary and its next step, for whoever may see the ticket: an agent's summary reads internal notes, a
/// customer's never does.
/// </summary>
public sealed class TicketSummaryKind : TicketSuggestionKind
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "TicketSummary";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TicketSummaryKind>("Ticket summary");

    private readonly TicketAIReader _reader;
    private readonly IAISuggestionService _suggestions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketSummaryKind"/> class.
    /// </summary>
    public TicketSummaryKind(TicketAIReader reader, IAISuggestionService suggestions, IStringLocalizer<TicketSummaryKind> stringLocalizer)
    {
        _reader = reader;
        _suggestions = suggestions;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public override string ToolDescription => "Summarizes a ticket and says the next step.";

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await _reader.CanAskAsync(context, TicketOperation.ViewAssigned, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _reader.FindAsync(context.SubjectId, context.User, TicketOperation.ViewAssigned, cancellationToken) is not { } ticket)
        {
            return AISuggestionResult.Fail(S["The ticket doesn't exist, or you may not see it."]);
        }

        if (await _reader.ModelAsync(ticket, cancellationToken) is not { } model)
        {
            return AISuggestionResult.Fail(S["This ticket's desk has no AI assistant."]);
        }

        var viewer = await _reader.ViewerAsync(context.User, ticket, cancellationToken);
        var read = await _reader.ReadAsync(ticket, cancellationToken: cancellationToken);
        var nextStep = S["Next step"].Value;

        return await _suggestions.SuggestAsync(new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            UserId = viewer.UserId,
            Model = model,
            TemplateId = TicketAIComposer.SummaryTemplate,
            Input = TicketAIComposer.SummaryInput(viewer, read),
            Read = answer => TicketAIComposer.ReadSummary(answer, nextStep),
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        return await _reader.FindAsync(suggestion.Subject.Id, user, TicketOperation.ViewAssigned, cancellationToken) is null
            ? AISuggestionApplyResult.Fail(S["The ticket doesn't exist, or you may not see it."])
            : new AISuggestionApplyResult { Route = TicketRoute(suggestion.Subject.Id) };
    }
}
