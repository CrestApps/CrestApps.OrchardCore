using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;

/// <summary>
/// Carries who is in a cohort.
/// </summary>
internal class MoodleCohortMemberCarrier : IMoodleRecordCarrier
{
    private readonly IEnumerable<ICohortService> _cohorts;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCohortMemberCarrier"/> class.
    /// </summary>
    /// <param name="cohorts">The cohorts of the site.</param>
    public MoodleCohortMemberCarrier(IEnumerable<ICohortService> cohorts)
    {
        _cohorts = cohorts;
    }

    /// <inheritdoc />
    public virtual string Kind => MoodleTables.CohortMembers;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.CohortMembers;

    /// <summary>
    /// Gets the kind of record people are members of.
    /// </summary>
    protected virtual string ParentKind => MoodleTables.Cohorts;

    /// <summary>
    /// Gets the column with the id of what people are members of.
    /// </summary>
    protected virtual string ParentColumn => "cohortid";

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var parents = await context.FindTargetsAsync(ParentKind, records.Select(record => record.Get(ParentColumn)), cancellationToken);
        var members = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record);

            plans.Add(plan);

            if (!MoodleCarryContext.HasParent(plan, parents, record.Get(ParentColumn), MoodleReasons.ParentNotBrought, out var cohort) ||
                !MoodleCarryContext.HasParent(plan, people, record.Get("userid"), MoodleReasons.PersonNotBrought, out var person))
            {
                continue;
            }

            if (cohort.IsEmpty || person.IsEmpty)
            {
                plan.Settle(ImportOutcome.Created);

                continue;
            }

            if (!members.TryGetValue(cohort.Id, out var inCohort))
            {
                members[cohort.Id] = inCohort = [.. await _cohorts.First().ListMemberIdsAsync(cohort.Id, cancellationToken)];
            }

            var isMember = inCohort.Contains(person.Id);

            plan.Target = new RecordRef(MoodleTargetKinds.CohortMember, person.Id);
            plan.GroupId = cohort.Id;
            plan.SourceHash = MoodleHash.Of(cohort.Id, person.Id);

            if (entries.GetValueOrDefault(record.Id) is { Target.IsEmpty: false })
            {
                // Somebody who was taken out of the cohort here stays out.
                plan.Settle(isMember ? ImportOutcome.Unchanged : ImportOutcome.Conflict, isMember ? null : MoodleReasons.DeletedHere);
            }
            else
            {
                plan.Settle(isMember ? ImportOutcome.Matched : ImportOutcome.Created);
            }

            // Two accounts of one person are one member.
            inCohort.Add(person.Id);
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var cohort in plans.Where(plan => plan.IsWrite).GroupBy(plan => plan.GroupId, StringComparer.Ordinal))
        {
            var added = await _cohorts.First().AddMembersAsync(cohort.Key, cohort.Select(plan => plan.Target.Id), context.Run.UserId, cancellationToken);

            foreach (var plan in cohort.Where(plan => !added.Contains(plan.Target.Id, StringComparer.Ordinal)))
            {
                plan.Target = default;
                plan.Skip(MoodleReasons.ParentNotBrought);
            }
        }
    }
}
