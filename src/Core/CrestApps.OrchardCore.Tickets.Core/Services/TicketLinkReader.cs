using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Documents;
using YesSql;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Reads which tickets link to which (the incidents of a problem, the problems that have incidents) from the shared
/// record links once <see cref="TicketRecordLinksStep"/> copied the ticket links there and verified the copy, and from
/// the tickets' own <see cref="TicketLinkIndex"/> until then. New links are written to both, so either answers the same.
/// </summary>
public sealed class TicketLinkReader
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketLinkReader"/> class.
    /// </summary>
    /// <param name="services">The scope's services; the record link store and the copy's report are optional.</param>
    public TicketLinkReader(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _services = services;
    }

    /// <summary>
    /// Returns whether the reads come from the record links: the copy finished and every ticket link was found there.
    /// </summary>
    /// <returns><see langword="true"/> when they do.</returns>
    public async Task<bool> ReadsRecordLinksAsync()
        => _services.GetService<IRecordLinkStore>() is not null
            && _services.GetService<IDocumentManager<TicketRecordLinksDocument>>() is { } documents
            && (await documents.GetOrCreateImmutableAsync()).Verified;

    /// <summary>
    /// The tickets that link to a ticket with a kind, such as the incidents that name a problem.
    /// </summary>
    /// <param name="ticketId">The ticket linked to.</param>
    /// <param name="kind">How the other tickets relate to it, a <see cref="Models.TicketLinkKinds"/> name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Their ids, each once.</returns>
    public async Task<IReadOnlyList<string>> LinkingTicketIdsAsync(string ticketId, string kind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(ticketId);
        ArgumentException.ThrowIfNullOrEmpty(kind);

        if (await ReadsRecordLinksAsync())
        {
            var store = _services.GetRequiredService<IRecordLinkStore>();
            var ticket = DefaultTicketService.SubjectOf(ticketId);
            var inverse = InverseOf(kind);

            return [.. (await store.ListAsync(ticket, cancellationToken))
                .Select(link => RecordLink.Same(link.To, ticket) && Is(link.Kind, kind) ? link.From
                    : RecordLink.Same(link.From, ticket) && Is(link.Kind, inverse) ? link.To
                    : default)
                .Where(IsTicket)
                .Select(record => record.Id)
                .Distinct(StringComparer.Ordinal)];
        }

        return [.. (await _services.GetRequiredService<ISession>().QueryIndex<TicketLinkIndex>(index => index.LinkedTicketId == ticketId && index.Kind == kind).ListAsync(cancellationToken))
            .Select(index => index.TicketId)
            .Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The tickets other tickets link to with a kind, such as every problem that has incidents.
    /// </summary>
    /// <param name="kind">How the other tickets relate to them, a <see cref="Models.TicketLinkKinds"/> name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Their ids, each once.</returns>
    public async Task<IReadOnlyList<string>> LinkedTicketIdsAsync(string kind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        if (await ReadsRecordLinksAsync())
        {
            var store = _services.GetRequiredService<IRecordLinkStore>();
            var inverse = InverseOf(kind);
            var targets = (await store.ListToAsync(TicketsConstants.RecordKind, null, kind, cancellationToken))
                .Where(link => IsTicket(link.From))
                .Select(link => link.To);

            if (!Is(inverse, kind))
            {
                targets = targets.Concat((await store.ListToAsync(TicketsConstants.RecordKind, null, inverse, cancellationToken))
                    .Where(link => IsTicket(link.To))
                    .Select(link => link.From));
            }

            return [.. targets.Where(IsTicket).Select(record => record.Id).Distinct(StringComparer.Ordinal)];
        }

        return [.. (await _services.GetRequiredService<ISession>().QueryIndex<TicketLinkIndex>(index => index.Kind == kind).ListAsync(cancellationToken))
            .Select(index => index.LinkedTicketId)
            .Distinct(StringComparer.Ordinal)];
    }

    private string InverseOf(string kind)
        => _services.GetService<Microsoft.Extensions.Options.IOptions<RecordLinkOptions>>()?.Value.InverseOf(kind) ?? kind;

    private static bool Is(string kind, string other)
        => string.Equals(kind, other, StringComparison.OrdinalIgnoreCase);

    private static bool IsTicket(RecordRef record)
        => !record.IsEmpty && string.Equals(record.Kind, TicketsConstants.RecordKind, StringComparison.OrdinalIgnoreCase);
}
