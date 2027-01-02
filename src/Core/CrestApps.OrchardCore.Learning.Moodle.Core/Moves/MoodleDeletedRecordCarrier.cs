using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Lists what an earlier run brought and a newer package of the whole site does not have any more. A person decides what
/// to do with each of them: nothing is ever deleted here.
/// </summary>
public sealed class MoodleDeletedRecordCarrier : IMoodleRecordCarrier
{
    private readonly IImportLedger _ledger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleDeletedRecordCarrier"/> class.
    /// </summary>
    /// <param name="ledger">What earlier runs brought.</param>
    public MoodleDeletedRecordCarrier(IImportLedger ledger)
    {
        _ledger = ledger;
    }

    /// <inheritdoc />
    public string Kind => MoodleLedgerKinds.DeletedRecords;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.DeletedRecords;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.IsWholeSite;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var system = MoodleSource.GetSourceSystem(context.Source.SiteKey);

        foreach (var table in context.Source.Tables.Order(StringComparer.Ordinal))
        {
            var present = context.Source.ReadAsync(table, cancellationToken).Select(record => record.Id);

            await foreach (var entry in _ledger.ReadMissingAsync(system, table, context.Run.ItemId, present, cancellationToken))
            {
                // One that was part of another record is gone with that one, which is listed. One without the number of a
                // row, such as an anonymous answer, can't be told from the others.
                if (entry is { Outcome: ImportOutcome.Matched, Reason: not null } || !entry.SourceId.All(char.IsAsciiDigit))
                {
                    continue;
                }

                yield return new MoodleRecord(Kind, $"{table}:{entry.SourceId}", new Dictionary<string, string>
                {
                    [nameof(entry.SourceKind)] = table,
                    [nameof(entry.Label)] = entry.Label,
                    [nameof(entry.GroupId)] = entry.GroupId,
                    [nameof(entry.PersonId)] = entry.PersonId,
                    [nameof(RecordRef.Kind)] = entry.Target.Kind,
                    [nameof(RecordRef.Id)] = entry.Target.Id,
                });
            }
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(records);

        // An enrollment or a grade has no name of its own. Whose it was tells the reader which one it is.
        var people = await context.FindAsync(
            MoodleTables.Users,
            records.Where(record => record.Get(nameof(ImportLedgerEntry.Label)) is null).Select(record => record.Get(nameof(ImportLedgerEntry.PersonId))),
            cancellationToken);

        return
        [
            .. records.Select(record => new MoodleCarryPlan(record)
            {
                Label = record.Get(nameof(ImportLedgerEntry.Label)) ?? people.GetValueOrDefault(record.Get(nameof(ImportLedgerEntry.PersonId)) ?? string.Empty)?.Label,
                GroupId = record.Get(nameof(ImportLedgerEntry.GroupId)),
                PersonId = record.Get(nameof(ImportLedgerEntry.PersonId)),
                Target = new RecordRef(record.Get(nameof(RecordRef.Kind)), record.Get(nameof(RecordRef.Id))),
            }.Skip(MoodleReasons.GoneInMoodle, record.Get(nameof(ImportLedgerEntry.SourceKind)))),
        ];
    }

    /// <inheritdoc />
    public Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
