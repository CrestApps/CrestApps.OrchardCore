using System.Globalization;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.ContentManagement;
using OrchardCore.Data.Documents;
using OrchardCore.Documents;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// The report of the copy of the ticket links into the shared record links: how many links of each kind the tickets
/// hold and how many of them were found among the record links. The tickets read the record links once it is verified.
/// </summary>
public sealed class TicketRecordLinksDocument : global::OrchardCore.Data.Documents.Document
{
    /// <summary>
    /// Gets or sets whether every ticket link was found among the record links.
    /// </summary>
    public bool Verified { get; set; }

    /// <summary>
    /// Gets or sets when the copy was verified, in UTC.
    /// </summary>
    public DateTime? VerifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets how many links of each kind the tickets hold.
    /// </summary>
    public Dictionary<string, int> TicketLinks { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets how many of them were found among the record links, by kind.
    /// </summary>
    public Dictionary<string, int> RecordLinks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Copies every ticket's links (<see cref="TicketPart.Links"/>) into the shared record links, a page of tickets at a
/// time, then reads them all again and checks each one is among the record links, counting both by kind into
/// <see cref="TicketRecordLinksDocument"/>. A link already there is not copied again, so running it twice copies each
/// link once. Until the report is verified, the tickets keep reading their own link index.
/// </summary>
public sealed class TicketRecordLinksStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Tickets.RecordLinks";

    private const int TicketsPerRun = 200;
    private const string CursorKey = "after";
    private const string PhaseKey = "phase";
    private const string VerifyPhase = "verify";
    private const string TicketLinksPrefix = "ticket:";
    private const string RecordLinksPrefix = "record:";

    private readonly ISession _session;
    private readonly IRecordLinkStore _links;
    private readonly IDocumentManager<TicketRecordLinksDocument> _reports;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketRecordLinksStep"/> class.
    /// </summary>
    public TicketRecordLinksStep(ISession session, IRecordLinkStore links, IDocumentManager<TicketRecordLinksDocument> reports, IClock clock)
    {
        _session = session;
        _links = links;
        _reports = reports;
        _clock = clock;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Asks for the step, from the first ticket again even while a run is under way.
    /// </summary>
    /// <param name="steps">The resumable steps.</param>
    /// <returns>A task.</returns>
    public static Task RequestAsync(ResumableSteps steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        return steps.RequestAsync(StepName, new Dictionary<string, string> { [CursorKey] = "0", [PhaseKey] = string.Empty });
    }

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var verifying = context.Data.TryGetValue(PhaseKey, out var phase) && phase == VerifyPhase;
        var afterId = context.Data.TryGetValue(CursorKey, out var cursor) && long.TryParse(cursor, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;

        if (afterId == 0)
        {
            foreach (var key in context.Data.Keys.Where(key => key.StartsWith(TicketLinksPrefix, StringComparison.Ordinal) || key.StartsWith(RecordLinksPrefix, StringComparison.Ordinal)).ToArray())
            {
                context.Data.Remove(key);
            }
        }

        var rows = (await _session.QueryIndex<TicketIndex>(index => index.Id > afterId)
            .OrderBy(index => index.Id)
            .Take(TicketsPerRun)
            .ListAsync(cancellationToken)).ToList();

        if (rows.Count > 0)
        {
            var rowIds = rows.Select(row => row.Id).ToArray();

            foreach (var ticket in await _session.Query<ContentItem, TicketIndex>(index => index.Id.IsIn(rowIds)).ListAsync(cancellationToken))
            {
                if (!ticket.Latest || !ticket.TryGet<TicketPart>(out var part))
                {
                    continue;
                }

                var from = DefaultTicketService.SubjectOf(ticket.ContentItemId);

                foreach (var link in part.Links.Where(link => !link.Record.IsEmpty && !string.IsNullOrWhiteSpace(link.Kind)))
                {
                    if (!verifying)
                    {
                        await _links.AddAsync(new RecordLink { From = from, To = link.Record, Kind = link.Kind }, cancellationToken);

                        continue;
                    }

                    Count(context, TicketLinksPrefix + link.Kind.Trim());

                    if (await _links.FindAsync(from, link.Record, link.Kind, cancellationToken) is not null)
                    {
                        Count(context, RecordLinksPrefix + link.Kind.Trim());
                    }
                }
            }
        }

        if (rows.Count == TicketsPerRun)
        {
            context.Data[CursorKey] = rows[^1].Id.ToString(CultureInfo.InvariantCulture);

            return false;
        }

        context.Data[CursorKey] = "0";

        if (!verifying)
        {
            // The copy is done; the next run checks it.
            context.Data[PhaseKey] = VerifyPhase;

            return false;
        }

        await ReportAsync(context);

        return true;
    }

    private async Task ReportAsync(ResumableStepContext context)
    {
        var report = await _reports.GetOrCreateMutableAsync();

        report.TicketLinks = Counts(context, TicketLinksPrefix);
        report.RecordLinks = Counts(context, RecordLinksPrefix);
        report.Verified = report.TicketLinks.All(pair => report.RecordLinks.TryGetValue(pair.Key, out var found) && found == pair.Value);
        report.VerifiedUtc = report.Verified ? _clock.UtcNow : null;

        await _reports.UpdateAsync(report);
    }

    private static void Count(ResumableStepContext context, string key)
        => context.Data[key] = ((context.Data.TryGetValue(key, out var value) && int.TryParse(value, CultureInfo.InvariantCulture, out var count) ? count : 0) + 1).ToString(CultureInfo.InvariantCulture);

    private static Dictionary<string, int> Counts(ResumableStepContext context, string prefix)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, value) in context.Data.Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal)))
        {
            counts[key[prefix.Length..]] = int.TryParse(value, CultureInfo.InvariantCulture, out var count) ? count : 0;
        }

        return counts;
    }
}
