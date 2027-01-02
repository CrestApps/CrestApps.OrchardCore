using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Changes.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// Reads the other changes planned in a change's window from the change index, and the configuration items each
/// affects from the shared record links, and finds the overlaps (<see cref="ChangeOverlaps"/>).
/// </summary>
public sealed class ChangeOverlapService
{
    private const int MaxCandidates = 200;

    private static readonly string[] _inactive = [nameof(ChangeState.Draft), nameof(ChangeState.Rejected), nameof(ChangeState.Closed), nameof(ChangeState.BackedOut)];

    private readonly ISession _session;
    private readonly IRecordLinkStore _links;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeOverlapService"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="links">The record links store.</param>
    public ChangeOverlapService(ISession session, IRecordLinkStore links)
    {
        _session = session;
        _links = links;
    }

    /// <summary>
    /// Finds the active changes planned at the same time as a change on the same configuration items.
    /// </summary>
    /// <param name="ticket">The change's ticket.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The overlaps, earliest first.</returns>
    public async Task<IReadOnlyList<ChangeOverlap>> FindAsync(ContentItem ticket, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var change = ticket.GetOrCreate<ChangePart>();

        if (change.IsTemplate || change.PlannedStartUtc is not { } start || change.PlannedEndUtc is not { } end || end <= start)
        {
            return [];
        }

        var self = new ChangeWindow(ticket.ContentItemId, ticket.GetOrCreate<TicketPart>().Number, start, end, await AssetsOfAsync(ticket.ContentItemId, cancellationToken));

        if (self.AssetIds.Count == 0)
        {
            return [];
        }

        var id = ticket.ContentItemId;
        DateTime? windowStart = start;
        DateTime? windowEnd = end;
        var rows = await _session.QueryIndex<ChangeIndex>(index =>
                index.ContentItemId != id
                && index.IsTemplate == false
                && index.PlannedStartUtc < windowEnd
                && index.PlannedEndUtc > windowStart
                && index.State.IsNotIn(_inactive))
            .Take(MaxCandidates)
            .ListAsync(cancellationToken);
        var others = new List<ChangeWindow>();

        foreach (var row in rows)
        {
            others.Add(new ChangeWindow(row.ContentItemId, row.Number, row.PlannedStartUtc ?? default, row.PlannedEndUtc ?? default, await AssetsOfAsync(row.ContentItemId, cancellationToken)));
        }

        return ChangeOverlaps.Find(self, others);
    }

    private async Task<IReadOnlyCollection<string>> AssetsOfAsync(string ticketId, CancellationToken cancellationToken)
        => [.. (await _links.ListAsync(new RecordRef(TicketsConstants.RecordKind, ticketId), cancellationToken))
            .Where(link => string.Equals(link.Kind, TicketsCmdbConstants.LinkKinds.AffectsAsset, StringComparison.OrdinalIgnoreCase)
                && RecordLink.Same(link.From, new RecordRef(TicketsConstants.RecordKind, ticketId))
                && string.Equals(link.To.Kind, TicketsCmdbConstants.AssetRecordKind, StringComparison.OrdinalIgnoreCase))
            .Select(link => link.To.Id)
            .Distinct(StringComparer.Ordinal)];
}
