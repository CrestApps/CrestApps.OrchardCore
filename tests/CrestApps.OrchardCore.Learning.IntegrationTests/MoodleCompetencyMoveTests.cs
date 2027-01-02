using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Certifications;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The competencies and learning plans of a Moodle site moved to a running site, as skills and learning paths.
/// </summary>
public sealed class MoodleCompetencyMoveTests
{
    private static readonly string[] _features = [SkillsConstants.Features.Skills, CertificationsConstants.Features.Competencies, ProgramsConstants.Features.Paths];
    private static readonly string[] _kinds =
    [
        MoodleTables.Competencies,
        MoodleTables.CourseCompetencies,
        MoodleTables.UserCompetencies,
        MoodleTables.CourseUserCompetencies,
        MoodleTables.PlanTemplates,
        MoodleTables.PlanTemplateCohorts,
        MoodleTables.Plans,
    ];

    private static readonly Dictionary<string, string> _answers = new()
    {
        ["competencies"] = "bring",
        ["competencies:level"] = "4",
        ["competencies:courses"] = "complete",
        ["plans"] = "bring",
    };

    [Fact]
    public async Task CompetenciesAndPlans_BecomeSkillsAndPaths()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-competencies", features: _features);
        var source = CreateSource();

        await CarryAsync(site, source, MoodleTables.Users);
        var courses = await site.AddCoursesAsync(source, "20", "21");

        // Act
        var predicted = await CarryAllAsync(site, source, isDryRun: true);
        var before = await DescribeSkillsAsync(site, "ada");
        var moved = await CarryAllAsync(site, source);
        var again = await CarryAllAsync(site, source);
        var differences = await CompareAsync(site, source);

        // Assert
        Assert.Empty(before);
        Assert.Equal(
            [
                "competency 1:Created",
                "competency 2:Created:CompetencyNested",
                "competency 3:Created",
                "competency 4:Created",
                "competency_coursecomp 20:2:Created",
                "competency_coursecomp 21:3:NotCarried:CompetencyNotEarned",
                "competency_usercomp 1:Created",
                "competency_usercomp 2:NotCarried:NotProficient",
                "competency_usercomp 3:NotCarried:NotProficient",
                "competency_usercompcourse 20:3:2:NotCarried:RatedInCourse",
                "competency_template 1:Created:PlanCompetenciesLeft",
                "competency_template 2:NotCarried:PlanWithoutCourses",
                "competency_templatecohort 1:NotCarried:PlanOfCohort",
                "competency_plan 1:Created",
                "competency_plan 2:Created",
                "competency_plan 3:NotCarried:PlanWithoutCourses",
                "competency_plan 4:NotCarried:PlanOfOnePerson",
                "competency_plan 5:NotCarried:PlanNotStarted",
            ],
            moved);
        Assert.Equal(moved, predicted);
        Assert.Equal(moved.Select(line => line.Contains(":Created", StringComparison.Ordinal) ? line[..line.IndexOf(":Created", StringComparison.Ordinal)] + ":Unchanged" : line), again);
        Assert.All(differences, line => Assert.DoesNotContain("Conflict", line, StringComparison.Ordinal));

        Assert.Equal(["Drives a forklift, level 4, from 2025-02-12"], await DescribeSkillsAsync(site, "ada"));
        Assert.Empty(await DescribeSkillsAsync(site, "bruno"));
        Assert.Equal(["Driving | Warehouse skills", "Drives a forklift | Warehouse skills", "Driving (Office) | Office", "Writes letters | Office"], await ListSkillsAsync(site));
        Assert.Equal(["Drives a forklift"], await ListCourseSkillsAsync(site, courses["20"]));
        Assert.Empty(await ListCourseSkillsAsync(site, courses["21"]));
        Assert.Equal($"Yard worker, draft: Drives a forklift (any of {courses["20"]}), Driving (any of {courses["21"]})", await DescribePathAsync(site));
        Assert.Equal("Completed, 2025-03-01T12:00:00", await DescribeProgressAsync(site, "ada"));
        Assert.Equal("InProgress, ", await DescribeProgressAsync(site, "bruno"));
    }

    [Fact]
    public async Task ASkillAndAnAssignmentOfThisSite_StayAsTheyAre()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-competencies-here", features: _features);
        var source = CreateSource();

        await CarryAsync(site, source, MoodleTables.Users);
        await site.RunAsync(async services =>
        {
            var skills = services.GetRequiredService<ISkillManager>();
            var skill = await skills.NewAsync();
            skill.Name = "drives a forklift";
            skill.Description = "Ours";
            await skills.CreateAsync(skill);

            return await services.GetRequiredService<ISkillAssignmentService>().AssignAsync(SkillSubject.User(await GetUserIdAsync(services, "ada")), new SkillAssignmentInput { SkillId = skill.ItemId, Proficiency = 2 }, "admin");
        });

        // Act
        var skills = await CarryAsync(site, source, MoodleTables.Competencies);
        var ratings = await CarryAsync(site, source, MoodleTables.UserCompetencies);
        var again = await CarryAsync(site, source, MoodleTables.UserCompetencies);

        // Assert
        Assert.Contains("2:Matched", skills);
        Assert.Contains("1:Matched", ratings);
        Assert.Contains("1:Unchanged", again);
        Assert.Equal("drives a forklift, level 2, from ", Assert.Single(await DescribeSkillsAsync(site, "ada")));
    }

    [Fact]
    public async Task WithoutTheFeatures_EveryRowSaysWhichOneIsOff()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-competencies-off");
        var source = CreateSource();

        // Act
        var moved = await CarryAllAsync(site, source);

        // Assert
        Assert.All(moved.Where(line => !line.Contains(MoodleTables.CourseUserCompetencies, StringComparison.Ordinal) && !line.Contains(MoodleTables.PlanTemplateCohorts, StringComparison.Ordinal)), line => Assert.EndsWith(":NotCarried:FeatureOff", line, StringComparison.Ordinal));
    }

    private static StubRecordSource CreateSource()
    {
        var rated = Seconds(new DateTime(2025, 2, 12, 12, 0, 0, DateTimeKind.Utc));
        var completed = Seconds(new DateTime(2025, 3, 1, 12, 0, 0, DateTimeKind.Utc));

        return new StubRecordSource()
            .AddPerson("3", "ada", "ada@lab.test", ("firstname", "Ada"), ("lastname", "Lovelace"))
            .AddPerson("4", "bruno", "bruno@lab.test", ("firstname", "Bruno"), ("lastname", "Silva"))
            .Add(MoodleTables.CompetencyFrameworks, "1", ("shortname", "Warehouse skills"))
            .Add(MoodleTables.CompetencyFrameworks, "2", ("shortname", "Office"))
            .Add(MoodleTables.Competencies, "1", ("shortname", "Driving"), ("competencyframeworkid", "1"), ("parentid", "0"))
            .Add(MoodleTables.Competencies, "2", ("shortname", "Drives a forklift"), ("competencyframeworkid", "1"), ("parentid", "1"), ("description", "<p>Up &amp; down</p>"))
            .Add(MoodleTables.Competencies, "3", ("shortname", "Driving"), ("competencyframeworkid", "2"), ("parentid", "0"))
            .Add(MoodleTables.Competencies, "4", ("shortname", "Writes letters"), ("competencyframeworkid", "2"), ("parentid", "0"))
            .Add(MoodleTables.CourseCompetencies, "20:2", ("courseid", "20"), ("competencyid", "2"), ("ruleoutcome", "2"))
            .Add(MoodleTables.CourseCompetencies, "21:3", ("courseid", "21"), ("competencyid", "3"), ("ruleoutcome", "1"))
            .Add(MoodleTables.UserCompetencies, "1", ("userid", "3"), ("competencyid", "2"), ("proficiency", "1"), ("timemodified", rated))
            .Add(MoodleTables.UserCompetencies, "2", ("userid", "4"), ("competencyid", "2"), ("proficiency", "0"), ("timemodified", rated))
            .Add(MoodleTables.UserCompetencies, "3", ("userid", "4"), ("competencyid", "3"), ("timemodified", rated))
            .Add(MoodleTables.CourseUserCompetencies, "20:3:2", ("courseid", "20"), ("userid", "3"), ("competencyid", "2"), ("proficiency", "1"))
            .Add(MoodleTables.PlanTemplates, "1", ("shortname", "Yard worker"), ("visible", "1"))
            .Add(MoodleTables.PlanTemplates, "2", ("shortname", "Clerk"), ("visible", "1"))
            .Add(MoodleTables.PlanTemplateCompetencies, "1", ("templateid", "1"), ("competencyid", "3"), ("sortorder", "2"))
            .Add(MoodleTables.PlanTemplateCompetencies, "2", ("templateid", "1"), ("competencyid", "2"), ("sortorder", "1"))
            .Add(MoodleTables.PlanTemplateCompetencies, "3", ("templateid", "1"), ("competencyid", "4"), ("sortorder", "3"))
            .Add(MoodleTables.PlanTemplateCompetencies, "4", ("templateid", "2"), ("competencyid", "4"), ("sortorder", "1"))
            .Add(MoodleTables.PlanTemplateCohorts, "1", ("templateid", "1"), ("cohortid", "7"))
            .Add(MoodleTables.Plans, "1", ("name", "Yard worker"), ("userid", "3"), ("origtemplateid", "1"), ("status", "2"), ("timecreated", rated), ("timemodified", completed))
            .Add(MoodleTables.Plans, "2", ("name", "Yard worker"), ("userid", "4"), ("templateid", "1"), ("status", "1"), ("timecreated", rated), ("timemodified", rated), ("duedate", "0"))
            .Add(MoodleTables.Plans, "3", ("name", "Clerk"), ("userid", "4"), ("templateid", "2"), ("status", "1"), ("timecreated", rated))
            .Add(MoodleTables.Plans, "4", ("name", "Mine"), ("userid", "4"), ("status", "1"), ("timecreated", rated))
            .Add(MoodleTables.Plans, "5", ("name", "Yard worker"), ("userid", "3"), ("templateid", "1"), ("status", "0"), ("timecreated", rated));
    }

    private static string Seconds(DateTime utc)
        => new DateTimeOffset(utc).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static Task<IReadOnlyList<string>> CarryAsync(MoodleMoveSite site, StubRecordSource source, string kind, bool isDryRun = false, string runId = null)
        => site.RunAsync(services => MoodleCarrying.CarryAsync(services, kind, source, _answers, isDryRun, userId: site.AdminId, runId: runId));

    private static async Task<List<string>> CarryAllAsync(MoodleMoveSite site, StubRecordSource source, bool isDryRun = false)
    {
        var lines = new List<string>();
        var runId = "all-" + Guid.NewGuid().ToString("N")[..8];

        foreach (var kind in _kinds)
        {
            lines.AddRange((await CarryAsync(site, source, kind, isDryRun, runId)).Select(line => $"{kind} {line}"));
        }

        return lines;
    }

    private static Task<List<string>> CompareAsync(MoodleMoveSite site, StubRecordSource source)
        => site.RunAsync(async services =>
        {
            var lines = new List<string>();
            var context = new MoodleCarryContext(new ImportRun { ItemId = "compare", SourceSystem = source.SiteKey }, source.Reopen(), new MoodleAnswers(), services.GetRequiredService<IImportLedger>()) { IsComparison = true };

            foreach (var checker in services.GetServices<IMoodleRecordChecker>().Where(checker => _kinds.Contains(checker.Kind)))
            {
                var records = new List<MoodleRecord>();

                await foreach (var record in checker.ReadAsync(context, TestContext.Current.CancellationToken))
                {
                    records.Add(record);
                }

                lines.AddRange((await checker.PlanAsync(context, records, TestContext.Current.CancellationToken)).Select(plan => $"{checker.Kind} {plan.Record.Id} {plan.Outcome}"));
            }

            Assert.Contains($"{MoodleTables.UserCompetencies} 1 Unchanged", lines);
            Assert.Contains($"{MoodleTables.Plans} 1 Unchanged", lines);

            return lines;
        });

    private static async Task<string> GetUserIdAsync(IServiceProvider services, string userName)
        => ((User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName)).UserId;

    private static Task<List<string>> DescribeSkillsAsync(MoodleMoveSite site, string userName)
        => site.RunAsync(async services =>
        {
            var skills = services.GetRequiredService<ISkillManager>();
            var lines = new List<string>();

            foreach (var assignment in await services.GetRequiredService<ISkillAssignmentService>().GetAssignmentsAsync(SkillSubject.User(await GetUserIdAsync(services, userName))))
            {
                lines.Add(FormattableString.Invariant($"{(await skills.FindByIdAsync(assignment.SkillId)).Name}, level {assignment.Proficiency}, from {assignment.EffectiveFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"));
            }

            return lines;
        });

    private static Task<List<string>> ListSkillsAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var skills = services.GetRequiredService<ISkillManager>();
            var lines = new List<string>();

            foreach (var name in new[] { "Driving", "Drives a forklift", "Driving (Office)", "Writes letters" })
            {
                var skill = await skills.FindByNameAsync(name);
                lines.Add($"{skill?.Name} | {skill?.Category}");
            }

            return lines;
        });

    private static Task<List<string>> ListCourseSkillsAsync(MoodleMoveSite site, string courseId)
        => site.RunAsync(async services =>
        {
            var skills = services.GetRequiredService<ISkillManager>();
            var course = await services.GetRequiredService<IContentManager>().GetAsync(courseId, VersionOptions.Latest);
            var names = new List<string>();

            foreach (var skillId in course.GetOrCreate<CompetenciesPart>().SkillIds)
            {
                names.Add((await skills.FindByIdAsync(skillId)).Name);
            }

            return names;
        });

    private static Task<ContentItem> FindPathAsync(IServiceProvider services)
        => services.GetRequiredService<ISession>().Query<ContentItem, ContentItemIndex>(index => index.ContentType == ProgramsConstants.LearningPathContentType && index.Latest).FirstOrDefaultAsync();

    private static Task<string> DescribePathAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var path = await FindPathAsync(services);
            var sets = path.GetOrCreate<LearningPathPart>().Sets.Select(set => $"{set.Title} ({(set.Join == LearningPathSetJoin.Any ? "any" : "all")} of {string.Join(", ", set.CourseIds)})");

            return $"{path.DisplayText}, {(path.Published ? "online" : "draft")}: {string.Join(", ", sets)}";
        });

    private static Task<string> DescribeProgressAsync(MoodleMoveSite site, string userName)
        => site.RunAsync(async services =>
        {
            var path = await FindPathAsync(services);
            var progress = await services.GetRequiredService<ILearningPathService>().FindProgressAsync(path.ContentItemId, await GetUserIdAsync(services, userName));

            return $"{progress.State}, {progress.CompletedUtc?.ToString("s", CultureInfo.InvariantCulture)}";
        });
}
