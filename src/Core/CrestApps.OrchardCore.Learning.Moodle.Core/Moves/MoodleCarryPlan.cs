using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// What a run will do, or did, with one record. The carrier decides it in
/// <see cref="IMoodleRecordCarrier.PlanAsync"/>, and only corrects it in <see cref="IMoodleRecordCarrier.CarryAsync"/>, so a
/// dry run tells what the run will do.
/// </summary>
public sealed class MoodleCarryPlan
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCarryPlan"/> class.
    /// </summary>
    /// <param name="record">The record in Moodle.</param>
    public MoodleCarryPlan(MoodleRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        Record = record;
    }

    /// <summary>
    /// Gets the record in Moodle.
    /// </summary>
    public MoodleRecord Record { get; }

    /// <summary>
    /// Gets or sets the outcome.
    /// </summary>
    public ImportOutcome Outcome { get; set; }

    /// <summary>
    /// Gets or sets why, when the outcome needs a reason.
    /// </summary>
    public ImportReason Reason { get; set; }

    /// <summary>
    /// Gets or sets the record here. It is empty in the plan of a record that is still to be made.
    /// </summary>
    public RecordRef Target { get; set; }

    /// <summary>
    /// Gets or sets a hash of the values that are carried.
    /// </summary>
    public string SourceHash { get; set; }

    /// <summary>
    /// Gets or sets the version or hash of the record here after it was written.
    /// </summary>
    public string TargetVersion { get; set; }

    /// <summary>
    /// Gets or sets other names Moodle has for the record, which its addresses use. See <see cref="MoodleAddressNames"/>.
    /// </summary>
    public IReadOnlyList<string> Aliases { get; set; }

    /// <summary>
    /// Gets or sets the id in Moodle of the course it belongs to, or of whatever else the report groups it by.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets a short text that helps a person recognize the record. The record of a person, or one with their number, may name them.
    /// </summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets the id in Moodle of the person the record is about, when the record itself doesn't say so.
    /// </summary>
    public string PersonId { get; set; }

    /// <summary>
    /// Gets or sets what the carrier keeps from the plan for the writing.
    /// </summary>
    public object State { get; set; }

    /// <summary>
    /// Gets what belongs to the record and is carried along with it, such as the activities of a course. The ledger gets
    /// an outcome for each.
    /// </summary>
    public IList<MoodleCarryPart> Parts { get; } = [];

    /// <summary>
    /// Gets whether something has to be written for the record.
    /// </summary>
    public bool IsWrite
        => Outcome is ImportOutcome.Created or ImportOutcome.Updated;

    /// <summary>
    /// Leaves the record out.
    /// </summary>
    /// <param name="code">Why, one of <see cref="MoodleReasons"/>.</param>
    /// <param name="values">The values of the reason.</param>
    /// <returns>This plan.</returns>
    public MoodleCarryPlan Skip(string code, params string[] values)
        => Settle(ImportOutcome.NotCarried, code, values);

    /// <summary>
    /// Says the record can't be carried because something is wrong.
    /// </summary>
    /// <param name="code">What is wrong, one of <see cref="MoodleReasons"/>.</param>
    /// <param name="values">The values of the reason.</param>
    /// <returns>This plan.</returns>
    public MoodleCarryPlan Fail(string code, params string[] values)
        => Settle(ImportOutcome.Failed, code, values);

    /// <summary>
    /// Sets the outcome with a reason.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="code">The reason, one of <see cref="MoodleReasons"/>.</param>
    /// <param name="values">The values of the reason.</param>
    /// <returns>This plan.</returns>
    public MoodleCarryPlan Settle(ImportOutcome outcome, string code = null, params string[] values)
    {
        Outcome = outcome;
        Reason = code is null ? null : new ImportReason(code, values);

        return this;
    }

    /// <summary>
    /// Decides between new, unchanged, changed and in conflict from what an earlier run wrote down: what changed only in
    /// Moodle is brought up to date, and what a person changed here since is kept.
    /// </summary>
    /// <param name="entry">What an earlier run wrote down, or <see langword="null"/>.</param>
    /// <param name="currentVersion">The version of the record here now, or <see langword="null"/> when it is gone.</param>
    /// <returns>This plan.</returns>
    public MoodleCarryPlan Compare(ImportLedgerEntry entry, string currentVersion)
    {
        if (entry is null || entry.Target.IsEmpty)
        {
            return Settle(ImportOutcome.Created);
        }

        Target = entry.Target;

        if (currentVersion is null)
        {
            // A person deleted it here: making it again would undo what they did.
            return Settle(ImportOutcome.Conflict, MoodleReasons.DeletedHere);
        }

        if (string.Equals(entry.SourceHash, SourceHash, StringComparison.Ordinal))
        {
            return Settle(ImportOutcome.Unchanged);
        }

        return string.Equals(entry.TargetVersion, currentVersion, StringComparison.Ordinal)
            ? Settle(ImportOutcome.Updated)
            : Settle(ImportOutcome.Conflict, MoodleReasons.ChangedHere);
    }

    internal ImportLedgerResult ToResult(ImportRun run, string kind)
        => new()
        {
            Key = new ExternalRecordKey(run.SourceSystem, kind, Record.Id),
            Outcome = Outcome,
            Reason = Reason,
            Target = Target,
            // Without a hash the next run sees that the record still has to be carried.
            SourceHash = Outcome.IsCarried() && Outcome != ImportOutcome.Conflict ? SourceHash : null,
            // The record here stays another one than the move left, so the next run keeps it too.
            TargetVersion = Outcome == ImportOutcome.Conflict ? null : TargetVersion,
            GroupId = GroupId,
            Aliases = Aliases,
            Label = Label,
            PersonId = PersonId ?? (kind == MoodleTables.Users ? Record.Id : Record.Get("userid") is { Length: > 0 } person && person != "0" ? person : null),
        };
}
