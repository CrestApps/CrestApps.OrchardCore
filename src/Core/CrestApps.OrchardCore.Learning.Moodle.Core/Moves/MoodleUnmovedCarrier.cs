using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Gives the records of a kind nothing here takes an outcome, so the report names each one that stays in Moodle.
/// </summary>
public sealed class MoodleUnmovedCarrier : IMoodleRecordCarrier
{
    private static readonly string[] _names = ["name", "subject", "concept"];

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleUnmovedCarrier"/> class.
    /// </summary>
    /// <param name="kind">The kind of records.</param>
    /// <param name="order">The place among the other kinds.</param>
    public MoodleUnmovedCarrier(
        string kind,
        int order)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        Kind = kind;
        Order = order;
    }

    /// <inheritdoc/>
    public string Kind { get; }

    /// <inheritdoc/>
    public int Order { get; }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(records);

        var people = await context.FindAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);

        return
        [
            .. records.Select(record => new MoodleCarryPlan(record)
            {
                GroupId = record.Get("courseid") ?? record.Get("course"),
                Label = Array.ConvertAll(_names, record.Get).FirstOrDefault(name => !string.IsNullOrEmpty(name))
                    ?? (record.Get("userid") is { Length: > 0 } person ? people.GetValueOrDefault(person)?.Label : null),
            }.Skip(MoodleReasons.KindNotMoved, Kind)),
        ];
    }

    /// <inheritdoc/>
    public Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
