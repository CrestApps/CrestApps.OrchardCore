using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Core.Indexes;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using YesSql;

namespace CrestApps.OrchardCore.TimeTracker.AI.Suggestions;

/// <summary>
/// The replies and notes a person wrote, on any record's timeline (tickets, work orders, project tasks...), as their
/// activity: each a moment of work on that record. Only the person's own entries are read.
/// </summary>
internal sealed class TimelineTimeActivitySource : ITimeActivitySource
{
    private const int Most = 500;
    private const int TitleLength = 80;

    private readonly ISession _session;

    public TimelineTimeActivitySource(ISession session)
    {
        _session = session;
    }

    public async Task<IReadOnlyList<TimeActivity>> ListAsync(string userId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var entries = await _session.Query<TimelineEntry, TimelineEntryIndex>(
                index => index.AuthorKind == PartyKinds.User && index.AuthorId == userId && index.CreatedUtc >= fromUtc && index.CreatedUtc < toUtc && !index.Redacted,
                collection: TimelineConstants.CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .Take(Most)
            .ListAsync(cancellationToken);

        return [.. entries
            .Where(entry => !entry.Subject.IsEmpty)
            .Select(entry => new TimeActivity(
                userId,
                entry.Subject.Kind + entry.Kind,
                entry.Subject,
                entry.CreatedUtc,
                null,
                Title(entry.Body)))];
    }

    private static string Title(string body)
    {
        var text = (body ?? string.Empty).ReplaceLineEndings(" ").Trim();

        return text.Length > TitleLength ? text[..TitleLength] + "…" : text;
    }
}
