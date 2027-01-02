using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares a kind of record about a person in a course with their enrollment here.
/// </summary>
internal abstract class MoodleLearnerChecker : MoodleRecordChecker
{
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly EnrollmentStore _enrollments;
    private readonly EnrollmentProgressStore _progress;

    protected MoodleLearnerChecker(
        EnrollmentStore enrollments,
        EnrollmentProgressStore progress,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _clock = clock;
        _localClock = localClock;
        _enrollments = enrollments;
        _progress = progress;
    }

    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        await PrepareAsync(context, [.. checks.Select(check => check.Record)], cancellationToken);

        var ids = checks.Select(check => check.Target.Id).Distinct(StringComparer.Ordinal).ToList();
        var enrollments = (await _enrollments.GetAsync(ids, cancellationToken)).ToDictionary(enrollment => enrollment.ItemId, StringComparer.Ordinal);
        var progress = (await _progress.ListByEnrollmentsAsync(ids, cancellationToken)).ToDictionary(item => item.EnrollmentId, StringComparer.Ordinal);

        foreach (var check in checks)
        {
            if (enrollments.GetValueOrDefault(check.Target.Id) is not { } enrollment)
            {
                check.Miss();

                continue;
            }

            var learned = progress.GetValueOrDefault(enrollment.ItemId) ?? new EnrollmentProgress();

            Compare(context, check.Record, check.Comparison, enrollment, learned);
            check.Settle();

            if (check.Comparison.Differs && await IsOfOtherAccountAsync(context, check.Record, enrollment, learned))
            {
                check.Plan.Skip(MoodleComparisonReasons.OtherAccount);
            }
        }
    }

    protected virtual Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <summary>
    /// Gets what a record is about besides the person, such as the activity.
    /// </summary>
    protected abstract string GetSubject(MoodleRecord record);

    protected abstract void Compare(MoodleCarryContext context, MoodleRecord record, MoodleComparison comparison, Enrollment enrollment, EnrollmentProgress progress);

    // Two accounts of one person have one enrollment here, and it can hold what only one of them has in Moodle.
    private async Task<bool> IsOfOtherAccountAsync(MoodleCarryContext context, MoodleRecord record, Enrollment enrollment, EnrollmentProgress progress)
    {
        var people = await MoodlePeople.GetAsync(context.Source);

        if (people.Find(record.Get("userid")) is not { IsUsable: true } person
            || !people.Shared.TryGetValue(person.EmailKey, out var accounts)
            || !context.Answers.Is(MoodlePeople.GetSharedEmailQuestion(person.EmailKey), MoodlePeopleAnswers.Merge))
        {
            return false;
        }

        var ids = accounts.Select(account => account.Id).ToHashSet(StringComparer.Ordinal);
        var records = await ReadSharedAsync(context, people);

        foreach (var other in records.Where(other => other.Id != record.Id && ids.Contains(other.Get("userid")) && GetSubject(other) == GetSubject(record)))
        {
            var comparison = new MoodleComparison(_clock, await _localClock.GetLocalTimeZoneAsync());

            Compare(context, other, comparison, enrollment, progress);

            if (!comparison.Differs)
            {
                return true;
            }
        }

        return false;
    }

    private Task<List<MoodleRecord>> ReadSharedAsync(MoodleCarryContext context, MoodlePeople people)
        => context.Source.RememberAsync("shared:" + Kind, async source =>
        {
            var ids = people.Shared.Values.SelectMany(accounts => accounts).Select(account => account.Id).ToHashSet(StringComparer.Ordinal);
            var records = new List<MoodleRecord>();

            await foreach (var record in source.ReadAsync(Kind))
            {
                if (ids.Contains(record.Get("userid") ?? string.Empty))
                {
                    records.Add(record);
                }
            }

            return records;
        });
}
