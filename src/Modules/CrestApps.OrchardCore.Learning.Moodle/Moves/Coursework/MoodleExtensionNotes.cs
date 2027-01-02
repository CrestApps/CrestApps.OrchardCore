using System.Globalization;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Tells of the people who have longer to hand in and have not done so yet, as the due date here is the same for everyone.
/// Work that was handed in knows the date it was due for this person.
/// </summary>
internal sealed class MoodleExtensionNotes : IMoodleRecordCarrier
{
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleExtensionNotes"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleExtensionNotes(
        IClock clock,
        ILocalClock localClock)
    {
        _clock = clock;
        _localClock = localClock;
    }

    /// <inheritdoc />
    public string Kind => MoodleLedgerKinds.ExtensionNotes;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Attempts;

    /// <inheritdoc />
    public int BatchSize => 200;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(MoodleTables.SubmissionFlags);

    /// <inheritdoc />
    public async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var longer = new Dictionary<(string, string), MoodleRecord>();

        await foreach (var flags in context.Source.ReadAsync(MoodleTables.SubmissionFlags, cancellationToken))
        {
            if (flags.GetTimeUtc("extensionduedate") > _clock.UtcNow)
            {
                longer[(flags.Get("coursemoduleid"), flags.Get("userid"))] = flags;
            }
        }

        if (longer.Count == 0)
        {
            yield break;
        }

        await foreach (var work in MoodleSubmissionWork.ReadAsync(context.Source, cancellationToken))
        {
            Leave(work);
        }

        await foreach (var work in MoodleSubmissionWork.ReadTeamsAsync(context.Source, cancellationToken))
        {
            Leave(work);
        }

        foreach (var flags in longer.Values)
        {
            yield return flags;
        }

        void Leave(MoodleRecord work)
        {
            if (MoodleSubmissionWork.IsKept(work))
            {
                longer.Remove((work.Get("coursemoduleid"), work.Get("userid")));
            }
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var activities = await MoodleActivities.GetAsync(context.Source);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var activity = activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty);
            var until = await _localClock.ConvertToLocalAsync(new DateTimeOffset(record.GetTimeUtc("extensionduedate").Value));

            plans.Add(new MoodleCarryPlan(record) { GroupId = activity?.CourseId, Label = activity?.Name }
                .Skip(MoodleReasons.ExtensionNotBrought, until.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
        }

        return plans;
    }

    /// <inheritdoc />
    public Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
