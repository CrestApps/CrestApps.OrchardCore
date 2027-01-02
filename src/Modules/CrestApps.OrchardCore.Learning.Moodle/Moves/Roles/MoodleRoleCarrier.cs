using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// Carries who has which role: a role on the site becomes a role here, one on a course a place on its staff, and one on a
/// category a place on the staff of every course below it, each of which the report lists.
/// </summary>
internal sealed class MoodleRoleCarrier : IMoodleRecordCarrier
{
    private readonly MoodleSiteRoles _siteRoles;
    private readonly MoodleCourseStaff _staff;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRoleCarrier"/> class.
    /// </summary>
    /// <param name="siteRoles">Gives roles of the site.</param>
    /// <param name="staff">Puts people on the staff of courses.</param>
    public MoodleRoleCarrier(MoodleSiteRoles siteRoles, MoodleCourseStaff staff)
    {
        _siteRoles = siteRoles;
        _staff = staff;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.RoleAssignments;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.CourseStaff;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var roles = await MoodleRoles.GetAsync(context.Source);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var courseIds = records.SelectMany(record => record.Get("contextlevel") switch
        {
            MoodleContextLevels.Course => [record.Get("instanceid")],
            MoodleContextLevels.Category => roles.GetCourses(record.Get("instanceid")),
            _ => [],
        });
        var batch = new MoodleRoleBatch(
            roles,
            await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken),
            await context.FindTargetsAsync(MoodleTables.Courses, courseIds, cancellationToken));
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record) { Label = roles.Find(record.Get("roleid"))?.Get("shortname") };

            plans.Add(plan);

            if (MoodleCarryContext.HasParent(plan, people, record.Get("userid"), MoodleReasons.PersonNotBrought, out var person))
            {
                await PlanAsync(context, plan, batch, person, cancellationToken);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        var all = plans.Concat(plans.SelectMany(plan => plan.Parts.Select(part => part.Plan))).ToList();

        await _staff.CarryAsync(context, all, cancellationToken);

        foreach (var plan in all)
        {
            await _siteRoles.CarryAsync(plan);
        }
    }

    private async Task PlanAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleRoleBatch batch, RecordRef person, CancellationToken cancellationToken)
    {
        var level = plan.Record.Get("contextlevel");

        if (batch.Roles.Find(plan.Record.Get("roleid")) is not { } role || level is not (MoodleContextLevels.Site or MoodleContextLevels.Category or MoodleContextLevels.Course))
        {
            plan.Skip(MoodleReasons.RoleLevel);

            return;
        }

        if (level != MoodleContextLevels.Site && MoodleRoles.IsLearner(role))
        {
            plan.Target = person;
            plan.Settle(ImportOutcome.Matched, MoodleReasons.LearnerRole);

            return;
        }

        var answer = context.Answers.Get(MoodleRoleAnswers.ForRole(level, role.Get("shortname")));

        if (level == MoodleContextLevels.Site && context.Answers.Is(MoodleRoleAnswers.ForAdministrator(plan.Record.Get("userid")), MoodleRoleAnswers.Yes))
        {
            answer = MoodleRoleAnswers.RolePrefix + _siteRoles.AdministratorRole;
        }

        if (answer is null or MoodleRoleAnswers.None)
        {
            plan.Skip(answer is null ? MoodleReasons.Unanswered : MoodleReasons.ChosenNot);

            return;
        }

        var entry = batch.Entries.GetValueOrDefault(plan.Record.Id);

        switch (level)
        {
            case MoodleContextLevels.Site:
                await _siteRoles.PlanAsync(context, plan, entry, person, MoodleRoleAnswers.GetSiteRole(answer) ?? answer, cancellationToken);

                break;

            case MoodleContextLevels.Course:
                if (MoodleCarryContext.HasParent(plan, batch.Courses, plan.Record.Get("instanceid"), MoodleReasons.ParentNotBrought, out var course))
                {
                    await _staff.PlanAsync(plan, entry, plan.Record.Get("instanceid"), course, person, answer);
                    await PlanSiteRoleAsync(context, plan, batch, person, answer, cancellationToken);
                }

                break;

            default:
                await PlanCategoryAsync(context, plan, batch, person, answer, cancellationToken);

                break;
        }
    }

    // Every course below the category gets a line of its own, so the report shows what the one role became.
    private async Task PlanCategoryAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleRoleBatch batch, RecordRef person, string role, CancellationToken cancellationToken)
    {
        var courses = batch.Roles.GetCourses(plan.Record.Get("instanceid")).Where(batch.Courses.ContainsKey).ToList();

        if (courses.Count == 0)
        {
            plan.Skip(MoodleReasons.NoCourses);

            return;
        }

        var ids = courses.ToDictionary(course => course, course => $"{plan.Record.Id}:{course}", StringComparer.Ordinal);
        var entries = await context.FindAsync(MoodleLedgerKinds.CategoryStaff, ids.Values, cancellationToken);

        foreach (var course in courses)
        {
            var part = new MoodleCarryPlan(new MoodleRecord(MoodleLedgerKinds.CategoryStaff, ids[course], new Dictionary<string, string>())) { Label = plan.Label };

            await _staff.PlanAsync(part, entries.GetValueOrDefault(ids[course]), course, batch.Courses[course], person, role);
            plan.Parts.Add(new MoodleCarryPart(MoodleLedgerKinds.CategoryStaff, part));
        }

        plan.Target = person;
        plan.Settle(plan.Parts.Any(part => part.Plan.IsWrite) ? ImportOutcome.Created : ImportOutcome.Unchanged);
        await PlanSiteRoleAsync(context, plan, batch, person, role, cancellationToken);
    }

    // A place on the staff of a course gives its rights only to people whose role on the site lets them manage courses of
    // their own.
    private async Task PlanSiteRoleAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleRoleBatch batch, RecordRef person, string role, CancellationToken cancellationToken)
    {
        var isEditor = role is LearningConstants.CourseStaffRoles.Instructor or LearningConstants.CourseStaffRoles.Assistant;
        var question = isEditor ? MoodleRoleAnswers.InstructorRole : MoodleRoleAnswers.GraderRole;

        if (MoodleRoleAnswers.GetSiteRole(context.Answers.Get(question)) is not { } siteRole)
        {
            return;
        }

        var id = $"{plan.Record.Get("userid")}:{(isEditor ? "instructor" : "grader")}";

        if (!batch.WithSiteRole.Add(id))
        {
            return;
        }

        var part = new MoodleCarryPlan(new MoodleRecord(MoodleLedgerKinds.StaffSiteRoles, id, new Dictionary<string, string> { ["userid"] = plan.Record.Get("userid") })) { Label = siteRole };
        var entry = (await context.FindAsync(MoodleLedgerKinds.StaffSiteRoles, [id], cancellationToken)).GetValueOrDefault(id);

        await _siteRoles.PlanAsync(context, part, entry, person, siteRole, cancellationToken);
        plan.Parts.Add(new MoodleCarryPart(MoodleLedgerKinds.StaffSiteRoles, part));
    }
}
