using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Gives the records of a kind nothing here takes an outcome, so the report names each one that stays in Moodle.
/// </summary>
public sealed class MoodleUnmovedCarrier : IMoodleRecordCarrier
{
    private static readonly string[] _names = ["name", "subject", "concept"];

    private readonly Func<MoodleRecord, bool> _filter;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleUnmovedCarrier"/> class.
    /// </summary>
    /// <param name="kind">The kind of records.</param>
    /// <param name="order">The place among the other kinds.</param>
    /// <param name="filter">Picks the records, when others of the kind have a place here.</param>
    public MoodleUnmovedCarrier(
        string kind,
        int order,
        Func<MoodleRecord, bool> filter = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        Kind = kind;
        Order = order;
        _filter = filter;
    }

    /// <inheritdoc/>
    public string Kind { get; }

    /// <inheritdoc/>
    public int Order { get; }

    /// <inheritdoc/>
    public IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var records = context.Source.ReadAsync(Kind, cancellationToken);

        return _filter is null ? records : records.Where(_filter);
    }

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
