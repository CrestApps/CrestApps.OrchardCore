using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Users;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares who is in a group of a course in Moodle with who is in its cohort here.
/// </summary>
internal sealed class MoodleGroupMemberChecker : MoodleCohortMemberChecker
{
    public MoodleGroupMemberChecker(
        IEnumerable<ICohortService> cohorts,
        IClock clock,
        ILocalClock localClock)
        : base(cohorts, clock, localClock)
    {
    }

    public override string Kind => MoodleTables.GroupMembers;

    protected override string ParentKind => MoodleTables.Groups;

    protected override string ParentColumn => "groupid";
}
