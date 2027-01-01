using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;

/// <summary>
/// Carries who is in a group of a course.
/// </summary>
internal sealed class MoodleGroupMemberCarrier : MoodleCohortMemberCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleGroupMemberCarrier"/> class.
    /// </summary>
    /// <param name="cohorts">The cohorts of the site.</param>
    public MoodleGroupMemberCarrier(IEnumerable<ICohortService> cohorts)
        : base(cohorts)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.GroupMembers;

    /// <inheritdoc />
    protected override string ParentKind => MoodleTables.Groups;

    /// <inheritdoc />
    protected override string ParentColumn => "groupid";
}
