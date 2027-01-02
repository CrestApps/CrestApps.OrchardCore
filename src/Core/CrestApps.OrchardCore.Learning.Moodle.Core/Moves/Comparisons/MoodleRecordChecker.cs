using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Compares one kind of record. What a run left out is left out here too, with the reason it had.
/// </summary>
public abstract class MoodleRecordChecker : IMoodleRecordChecker
{
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRecordChecker"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">Gives the time zone of the site.</param>
    protected MoodleRecordChecker(
        IClock clock,
        ILocalClock localClock)
    {
        _clock = clock;
        _localClock = localClock;
    }

    /// <inheritdoc/>
    public abstract string Kind { get; }

    /// <inheritdoc/>
    public abstract int Order { get; }

    /// <inheritdoc/>
    public virtual int BatchSize => 0;

    /// <inheritdoc />
    public virtual bool CanRead(IMoodleRecordSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.Tables.Contains(Kind);
    }

    /// <inheritdoc />
    public virtual IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Source.ReadAsync(Kind, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(records);

        var entries = await FindEntriesAsync(context, records, cancellationToken);
        var people = await context.FindAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var timeZone = await _localClock.GetLocalTimeZoneAsync();
        var plans = new List<MoodleCarryPlan>();
        var checks = new List<MoodleRecordCheck>();

        foreach (var record in records)
        {
            var entry = entries.GetValueOrDefault(record.Id);
            var person = people.GetValueOrDefault(record.Get("userid") ?? string.Empty)?.Label;
            var plan = new MoodleCarryPlan(record)
            {
                GroupId = entry?.GroupId,
                Label = string.Join(": ", new[] { person, entry?.Label }.Where(text => !string.IsNullOrEmpty(text)).Distinct(StringComparer.Ordinal)),
            };

            plans.Add(plan);

            if (CanCompare(plan, entry))
            {
                checks.Add(new MoodleRecordCheck(plan, entry.Target, new MoodleComparison(_clock, timeZone)));
            }
        }

        await CompareAsync(context, checks, cancellationToken);

        return plans;
    }

    /// <summary>
    /// Finds what the records became. The ledger says it, unless the kind has no entries of its own.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="records">The records.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>An entry for each record that is known, by its id.</returns>
    protected virtual Task<IReadOnlyDictionary<string, ImportLedgerEntry>> FindEntriesAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
        => context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);

    /// <summary>
    /// Compares the records a run brought, and settles the plan of each.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="checks">The records.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    protected abstract Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken);

    /// <summary>
    /// Settles a record that can't be compared, as no run brought it.
    /// </summary>
    /// <param name="plan">The plan of the record.</param>
    /// <param name="entry">What the runs made of it.</param>
    /// <returns><see langword="true"/> when it was brought, so it can be compared.</returns>
    protected static bool CanCompare(MoodleCarryPlan plan, ImportLedgerEntry entry)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (entry is null)
        {
            plan.Settle(ImportOutcome.Conflict, MoodleComparisonReasons.NotMoved);

            return false;
        }

        plan.Target = entry.Target;

        if (entry.Outcome == ImportOutcome.NotCarried)
        {
            plan.Skip(entry.Reason?.Code, entry.Reason?.Values ?? []);

            return false;
        }

        if (entry.Outcome == ImportOutcome.Failed || entry.Target.IsEmpty)
        {
            plan.Settle(ImportOutcome.Conflict, MoodleComparisonReasons.Missing);

            return false;
        }

        return true;
    }
}
