using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Looks at one kind of record from Moodle and says what is to become, or became, of each. A run gives it the records a
/// batch at a time.
/// </summary>
public interface IMoodleRecordStage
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
}
