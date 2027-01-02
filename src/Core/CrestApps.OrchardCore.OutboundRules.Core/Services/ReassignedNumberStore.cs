using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Facts;
using YesSql;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps the answers in the site's database.
/// </summary>
public sealed class ReassignedNumberStore : IReassignedNumberStore
{
    private const int MaximumAnswers = 50;

    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReassignedNumberStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ReassignedNumberStore(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<ReassignedNumberRecord> FindAsync(string number, DateOnly since, CancellationToken cancellationToken = default)
    {
        var records = await ListAsync(number, cancellationToken);

        return records.FirstOrDefault(record => Settles(record, since));
    }

    /// <inheritdoc/>
    public async Task SaveAsync(ReassignedNumberRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        var same = (await ListAsync(record.Number, cancellationToken)).FirstOrDefault(known => known.Since == record.Since);

        if (same is null)
        {
            await _session.SaveAsync(record, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);

            return;
        }

        // A file can hold an older answer than the one on record.
        if (record.AskedUtc < same.AskedUtc)
        {
            return;
        }

        same.Answer = record.Answer;
        same.AskedUtc = record.AskedUtc;

        await _session.SaveAsync(same, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> DeleteAsync(string number, CancellationToken cancellationToken = default)
    {
        var records = await ListAsync(number, cancellationToken);

        foreach (var record in records)
        {
            _session.Delete(record, OutboundRulesConstants.CollectionName);
        }

        return records.Length;
    }

    // "Not given up since January" also says "not since June", and "given up since June" also says "since January".
    private static bool Settles(ReassignedNumberRecord record, DateOnly since)
        => record.Answer switch
        {
            ReassignedNumberAnswer.No => record.Since <= since,
            ReassignedNumberAnswer.Yes => record.Since >= since,
            _ => record.Since == since,
        };

    private async Task<ReassignedNumberRecord[]> ListAsync(string number, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(number)
            ? []
            : [.. await _session
                .Query<ReassignedNumberRecord, ReassignedNumberIndex>(index => index.Number == number, collection: OutboundRulesConstants.CollectionName)
                .OrderByDescending(index => index.AskedUtc)
                .Take(MaximumAnswers)
                .ListAsync(cancellationToken)];
}
