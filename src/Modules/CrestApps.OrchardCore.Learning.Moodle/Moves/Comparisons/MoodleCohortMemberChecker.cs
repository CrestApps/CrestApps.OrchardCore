using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Users;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares who is in a cohort of Moodle with who is in the one here.
/// </summary>
internal class MoodleCohortMemberChecker : MoodleRecordChecker
{
    private readonly IEnumerable<ICohortService> _cohorts;

    public MoodleCohortMemberChecker(
        IEnumerable<ICohortService> cohorts,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _cohorts = cohorts;
    }

    public override string Kind => MoodleTables.CohortMembers;

    public override int Order => MoodleStageOrder.CohortMembers;

    protected virtual string ParentKind => MoodleTables.Cohorts;

    protected virtual string ParentColumn => "cohortid";

    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var cohorts = await context.FindTargetsAsync(ParentKind, checks.Select(check => check.Record.Get(ParentColumn)), cancellationToken);
        var members = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var check in checks)
        {
            if (_cohorts.FirstOrDefault() is not { } service || cohorts.GetValueOrDefault(check.Record.Get(ParentColumn) ?? string.Empty).Id is not { Length: > 0 } cohortId)
            {
                check.Miss();

                continue;
            }

            if (!members.TryGetValue(cohortId, out var inCohort))
            {
                members[cohortId] = inCohort = [.. await service.ListMemberIdsAsync(cohortId, cancellationToken)];
            }

            check.Comparison.Flag(MoodleComparedFields.Member, inMoodle: true, here: inCohort.Contains(check.Target.Id));
            check.Settle();
        }
    }
}
