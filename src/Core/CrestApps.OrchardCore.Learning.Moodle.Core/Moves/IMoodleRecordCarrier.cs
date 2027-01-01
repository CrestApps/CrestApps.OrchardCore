using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Carries one kind of record from Moodle. A run gives it the records a batch at a time. Everything it writes goes through
/// the current session, which the run saves together with the ledger, so a batch is either carried and written down or not
/// carried at all.
/// </summary>
public interface IMoodleRecordCarrier
{
    /// <summary>
    /// Gets the kind, one of <see cref="MoodleTables"/>, which is also the kind of its records in the ledger.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets its place among the stages, one of <see cref="MoodleStageOrder"/>.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Gets whether a source can have such records.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(Kind);

    /// <summary>
    /// Gets how many records are carried together. Zero is the size the site chose.
    /// </summary>
    int BatchSize
        => 0;

    /// <summary>
    /// Reads the records, always in the same order.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => context.Source.ReadAsync(Kind, cancellationToken);

    /// <summary>
    /// Decides what is to be done with each record, and writes nothing.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="records">The records.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A plan for each record, in their order.</returns>
    Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default);

    /// <summary>
    /// Does what was planned. A dry run never calls it.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="plans">The plans. The carrier sets the record here and its version on those it writes.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default);
}
