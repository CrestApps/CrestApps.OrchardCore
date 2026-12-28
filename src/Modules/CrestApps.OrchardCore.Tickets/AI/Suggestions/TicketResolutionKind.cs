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
/// A suggested resolution: the steps that fixed the same problem before, from the knowledge articles and the account's
/// own solved tickets the user may read, each cited.
/// </summary>
public sealed class TicketResolutionKind : TicketSuggestionKind
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "TicketResolution";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TicketResolutionKind>("Suggested resolution");

    private readonly TicketAIReader _reader;
    private readonly IEnumerable<ITicketAISourceProvider> _sources;
    private readonly IAISuggestionService _suggestions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketResolutionKind"/> class.
    /// </summary>
    public TicketResolutionKind(TicketAIReader reader, IEnumerable<ITicketAISourceProvider> sources, IAISuggestionService suggestions, IStringLocalizer<TicketResolutionKind> stringLocalizer)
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
    public override string ToolDescription => "Suggests how to resolve a ticket, from the knowledge articles and the account's solved tickets, and lists them.";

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
        var sources = await TicketAISources.FindAsync(_sources, ticket, context.User, viewer, read, customerFacing: !viewer.SeesInternal, cancellationToken);
        var nothingFound = S["I couldn't find a matching article or solved ticket you may use."].Value;

        var request = new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            UserId = viewer.UserId,
            Model = model,
            TemplateId = TicketAIComposer.ResolutionTemplate,
            Input = TicketAIComposer.ResolutionInput(viewer, read, sources),
            Read = answer => TicketAIComposer.ReadResolution(answer, sources, nothingFound),
        };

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

        return await _reader.FindAsync(suggestion.Subject.Id, user, TicketOperation.ViewAssigned, cancellationToken) is null
            ? AISuggestionApplyResult.Fail(S["The ticket doesn't exist, or you may not see it."])
            : new AISuggestionApplyResult { Route = TicketRoute(suggestion.Subject.Id) };
    }
}

/// <summary>
/// Gathers the sources of a ticket suggestion from every provider, and keeps those the viewer may read.
/// </summary>
internal static class TicketAISources
{
    public static async Task<IReadOnlyList<TicketAISource>> FindAsync(IEnumerable<ITicketAISourceProvider> providers, ContentItem ticket, ClaimsPrincipal user, TicketAIViewer viewer, TicketAITicket read, bool customerFacing, CancellationToken cancellationToken)
    {
        var text = string.Join(" ", new[] { read.Subject }.Concat(read.Thread.Where(message => message.FromCustomer && !message.Internal).Select(message => message.Text)));
        var found = new List<TicketAISource>();

        foreach (var provider in providers)
        {
            found.AddRange(await provider.FindAsync(new TicketAISourceQuery
            {
                Ticket = ticket,
                User = user,
                Text = text,
                CustomerFacing = customerFacing,
                Take = 5,
            }, cancellationToken));
        }

        return TicketAIComposer.Readable(viewer, read.AccountId, found, customerFacing, take: 8);
    }
}
