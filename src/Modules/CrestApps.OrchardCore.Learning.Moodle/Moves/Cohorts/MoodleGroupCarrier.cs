using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;

/// <summary>
/// Carries the groups of courses, each as a cohort with the short name of its course in front.
/// </summary>
internal sealed class MoodleGroupCarrier : MoodleCohortCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleGroupCarrier"/> class.
    /// </summary>
    /// <param name="cohorts">The cohorts of the site.</param>
    public MoodleGroupCarrier(IEnumerable<ICohortService> cohorts)
        : base(cohorts)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.Groups;

    /// <inheritdoc />
    protected override string GetName(MoodleCarryContext context, MoodleRecord record)
    {
        var course = context.Source.Courses.FirstOrDefault(course => course.Id == record.Get("courseid"));

        return Shorten($"{course?.ShortName ?? record.Get("courseid")}: {record.Get("name")}", record.Id);
    }

    /// <inheritdoc />
    protected override bool IsWanted(MoodleCarryContext context)
        => context.Answers.Is(MoodleCohortAnswers.Groups, MoodleCohortAnswers.Cohort);

    /// <inheritdoc />
    protected override bool JoinsSameName(MoodleCarryContext context)
        => false; // A group is of one course only, so a cohort here with its name is something else.
}
