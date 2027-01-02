using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The enrolments, completions and grades of a Moodle site moved to a running site.
/// </summary>
public sealed class MoodleLearnerMoveTests
{
    // Two accounts of the lab have one email address, and the test says they are one person.
    private const string Merged = "hana";
    private const string MergedInto = "gus";

    private static readonly string[] _teachers = ["jo", "kai"];

    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task EveryLearnerOfTheLab_HasWhatMoodleSaysTheyHave(string version)
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-learners");
        var source = await site.AddSourceAsync(version, "FORK-1", "FIRE", "VAN");
        using var expected = JsonDocument.Parse(await File.ReadAllTextAsync(MoodleLabBackups.ExpectedPath, TestContext.Current.CancellationToken));

        // Act
        await site.MoveAsync(source, answerWith: key => key.StartsWith("activity:", StringComparison.Ordinal) ? "leave" : "merge");

        // Assert: the state of each person in each course, and when they completed what.
        var learners = await site.DescribeLearnersAsync();
        Assert.Equal(GetStates(expected), learners.Select(line => line[..line.IndexOf('%', StringComparison.Ordinal)]).Select(WithoutPercent));
        Assert.Equal(GetCompletedActivities(expected), learners.SelectMany(ToCompletedActivities).Order(StringComparer.Ordinal));

        // The final grades as Moodle shows them, next to the one a teacher set by hand.
        Assert.Equal(
            ["Fire safety, ada 92.50", "Fire safety, bruno 61.00", "Fire safety, chen 70.00", "Forklift basics, ada 89.29", "Forklift basics, bruno 6.88", "Forklift basics, dora 21.43"],
            await GetGradesAsync(site));

        // A grade without an activity is coursework in the course, that nobody has to do to complete it.
        Assert.Equal(
            ["Fire drill 0", "Practical 1", "Test 1 1 Tests", "Test 2 1 Tests", "Test 3 1 Tests"],
            await GetGradingAsync(site, "Fire safety"));
    }

    [Fact]
    public async Task EnrolmentsOfEveryKind_GiveTheAccessTheyGaveInMoodle()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-enrolments");
        var soon = DateTimeOffset.UtcNow.AddDays(30);
        var past = new DateTimeOffset(2025, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var source = new StubRecordSource()
            .Add(MoodleTables.Courses, "20", ("fullname", "Typing"))
            .Add(MoodleTables.CourseModules, "201", ("course", "20"), ("modulename", "url"), ("visible", "1"))
            .Add(MoodleTables.EnrolmentMethods, "1", ("courseid", "20"), ("enrol", "manual"), ("status", "0"))
            .Add(MoodleTables.EnrolmentMethods, "2", ("courseid", "20"), ("enrol", "self"), ("status", "0"));

        foreach (var (id, name) in new[] { ("1", "two"), ("2", "later"), ("3", "half"), ("4", "gone"), ("5", "left"), ("6", "here") })
        {
            source.AddPerson(id, name, name + "@lab.test");
        }

        Enrol(source, "1", "1", "1", past, null);
        Enrol(source, "2", "2", "1", past.AddDays(1), soon);
        Enrol(source, "3", "1", "2", soon, null);
        Enrol(source, "4", "1", "3", past, null, isSuspended: true);
        Enrol(source, "5", "2", "3", past, null);
        Enrol(source, "6", "1", "6", past, null);

        source
            .Add(MoodleTables.CourseModuleCompletions, "1", ("coursemoduleid", "201"), ("userid", "5"), ("completionstate", "1"), ("timemodified", Seconds(past)))
            .Add(MoodleTables.CourseModuleCompletions, "2", ("coursemoduleid", "999"), ("userid", "5"), ("completionstate", "1"), ("timemodified", Seconds(past)))
            .Add(MoodleTables.CourseCompletions, "1", ("course", "20"), ("userid", "4"), ("timecompleted", Seconds(past)));

        await site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.Users, source));
        var courses = await site.AddCoursesAsync(source, "20");
        await EnrollHereAsync(site, courses["20"], "here");

        // Act
        var enrolments = await CarryAsync(site, MoodleTables.Enrolments, source);
        var activities = await CarryAsync(site, MoodleTables.CourseModuleCompletions, source);
        var completions = await CarryAsync(site, MoodleTables.CourseCompletions, source);

        // Assert
        Assert.Equal(["1:Created", "2:Created", "3:Created:StartsLater", "4:Created", "5:Created", "6:Conflict:EnrolledHere"], enrolments);
        Assert.Equal(["1:Created", "2:NotCarried:ParentNotBrought"], activities);
        Assert.Equal(["1:Created"], completions);
        Assert.Equal(
            [
                $"Course 20, gone: Completed 2025-01-01T12:00:00 100%  |  | ",
                $"Course 20, half: Active  0%  | Moodle 2025-01-01T12:00:00 | ",
                $"Course 20, here: Active  0%  | {LearningConstants.EnrollmentSources.Manual} | ",
                $"Course 20, later: Suspended  0%  | Moodle {soon.UtcDateTime:s} | ",
                $"Course 20, left: Withdrawn  100%  |  | Link 20=Completed 2025-01-01T12:00:00",
                $"Course 20, two: Active  0%  | Moodle 2025-01-01T12:00:00, Moodle 2025-01-02T12:00:00 {soon.UtcDateTime:s} | ",
            ],
            (await site.DescribeLearnersAsync()).Select(line => line.Contains(", here:", StringComparison.Ordinal) ? HereWithoutDate(line) : line));

        // Act: Moodle and this site both move on.
        source.Add(MoodleTables.Enrolments, "5", ("enrolid", "2"), ("userid", "3"), ("status", "0"), ("timestart", Seconds(past)), ("timeend", Seconds(soon)));
        source.Add(MoodleTables.Enrolments, "1", ("enrolid", "1"), ("userid", "1"), ("status", "1"), ("timestart", Seconds(past)), ("timeend", "0"));
        await OpenHereAsync(site, courses["20"], "two");
        var again = await CarryAsync(site, MoodleTables.Enrolments, source);

        // Assert: what a learner did here since is never undone.
        Assert.Equal(["1:Conflict:ChangedHere", "2:Unchanged", "3:Unchanged", "4:Unchanged", "5:Updated", "6:Conflict:EnrolledHere"], again.Order(StringComparer.Ordinal));
        Assert.Contains($"Course 20, half: Active  0%  | Moodle 2025-01-01T12:00:00 {soon.UtcDateTime:s} | ", await site.DescribeLearnersAsync());
    }

    [Fact]
    public async Task HowACourseIsGraded_FollowsMoodle_UntilSomebodyChangesItHere()
    {
        // Arrange: a link that counts twice as much as a grade for practical work, letters, and a grade for each.
        await using var site = await MoodleMoveSite.StartAsync("moodle-grades");
        var source = new StubRecordSource()
            .AddPerson("1", "ada", "ada@lab.test")
            .Add(MoodleTables.Courses, "20", ("fullname", "Typing"))
            .Add(MoodleTables.GradeCategories, "30", ("courseid", "20"), ("aggregation", "10"))
            .Add(MoodleTables.GradeItems, "1", ("courseid", "20"), ("itemtype", "course"), ("iteminstance", "30"), ("gradetype", "1"), ("grademax", "100"), ("gradepass", "60"))
            .Add(MoodleTables.GradeItems, "2", ("courseid", "20"), ("itemtype", "mod"), ("itemname", "Link"), ("coursemoduleid", "201"), ("categoryid", "30"), ("gradetype", "1"), ("grademax", "10"), ("aggregationcoef", "2"))
            .Add(MoodleTables.GradeItems, "3", ("courseid", "20"), ("itemtype", "manual"), ("itemname", "Practical"), ("categoryid", "30"), ("gradetype", "1"), ("grademax", "50"), ("aggregationcoef", "1"))
            .Add(MoodleTables.GradeLetters, "1", ("courseid", "20"), ("letter", "Pass"), ("lowerboundary", "60"))
            .Add(MoodleTables.GradeLetters, "2", ("courseid", "20"), ("letter", "Not yet"), ("lowerboundary", "0"))
            .Add(MoodleTables.Grades, "1", ("itemid", "1"), ("userid", "1"), ("finalgrade", "90"), ("rawgrademin", "0"), ("rawgrademax", "100"))
            .Add(MoodleTables.Grades, "2", ("itemid", "2"), ("userid", "1"), ("finalgrade", "9"))
            .Add(MoodleTables.Grades, "3", ("itemid", "3"), ("userid", "1"), ("finalgrade", "45"), ("timemodified", "1735732800"), ("feedback", "<p>Well done.</p>"));
        var answers = new Dictionary<string, string> { ["grades:manual"] = "signoff" };
        string[] kinds = [MoodleTables.GradeItems, MoodleLedgerKinds.Gradebooks, MoodleTables.GradeLetters, MoodleTables.Grades];
        await site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.Users, source));
        var courses = await site.AddCoursesAsync(source, "20");

        async Task<List<string>> CarryAllAsync(bool isDryRun = false)
        {
            var outcomes = new List<string>();

            foreach (var kind in kinds)
            {
                outcomes.AddRange(await site.RunAsync(services => MoodleCarrying.CarryAsync(services, kind, source, answers, isDryRun, userId: site.AdminId)));
            }

            return outcomes;
        }

        // Act
        var first = await CarryAllAsync();
        var second = await CarryAllAsync();

        // Assert: what Moodle works out from these scores is what is worked out here, so no difference is told.
        Assert.Equal(["1:Matched:PartOfCourse", "2:Matched:PartOfActivity", "3:Created", "20:Created", "1:Created", "2:Created", "1:Created", "2:Created", "3:Created"], first);
        Assert.DoesNotContain(second, outcome => outcome.Contains("Created", StringComparison.Ordinal) || outcome.Contains("Updated", StringComparison.Ordinal));
        Assert.Equal(["Typing, ada 90.00"], (await GetGradesAsync(site)).Select(grade => grade.Replace("Course 20", "Typing", StringComparison.Ordinal)));
        Assert.Contains("Practical=Completed 2025-01-01T12:00:00 90", Assert.Single(await site.DescribeLearnersAsync()), StringComparison.Ordinal);

        var scale = await site.RunAsync(async services => Assert.Single(await services.GetRequiredService<GradeScaleStore>().GetAllAsync()));
        Assert.Equal("Letters of Typing", scale.Name);
        Assert.Equal(["Pass True", "Not yet False"], scale.Bands.Select(band => $"{band.Label} {band.Passing}"));

        // Act: the weight changes in Moodle, then here, then in Moodle again.
        source.Add(MoodleTables.GradeItems, "2", ("courseid", "20"), ("itemtype", "mod"), ("itemname", "Link"), ("coursemoduleid", "201"), ("categoryid", "30"), ("gradetype", "1"), ("grademax", "10"), ("aggregationcoef", "3"));
        var changed = await CarryAllAsync();
        await SetWeightAsync(site, courses["20"], 7);
        source.Add(MoodleTables.GradeItems, "2", ("courseid", "20"), ("itemtype", "mod"), ("itemname", "Link"), ("coursemoduleid", "201"), ("categoryid", "30"), ("gradetype", "1"), ("grademax", "10"), ("aggregationcoef", "4"));
        var changedHere = await CarryAllAsync();

        // Assert
        Assert.Contains("20:Updated", changed);
        Assert.Contains("20:Conflict:ChangedHere", changedHere);
        Assert.Contains("Link 20 7", await GetGradingAsync(site, "Course 20"));
    }

    private static Task<bool> SetWeightAsync(MoodleMoveSite site, string courseId, decimal weight)
        => site.RunAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var outline = await services.GetRequiredService<ICourseStructureService>().GetLatestOutlineAsync(await contents.GetAsync(courseId, VersionOptions.Latest));
            var item = await contents.GetAsync(outline.Entries[0].Item.ContentItemId, VersionOptions.DraftRequired);

            item.Alter<CourseItemPart>(part => part.Weight = weight);
            await contents.SaveDraftAsync(item);

            return true;
        });

    private static Task<IReadOnlyList<string>> CarryAsync(MoodleMoveSite site, string kind, StubRecordSource source)
        => site.RunAsync(services => MoodleCarrying.CarryAsync(services, kind, source, userId: site.AdminId));

    private static void Enrol(StubRecordSource source, string id, string methodId, string personId, DateTimeOffset start, DateTimeOffset? end, bool isSuspended = false)
        => source.Add(MoodleTables.Enrolments, id, ("enrolid", methodId), ("userid", personId), ("status", isSuspended ? "1" : "0"), ("timestart", Seconds(start)), ("timeend", end is { } value ? Seconds(value) : "0"));

    private static string Seconds(DateTimeOffset time)
        => time.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static Task<bool> EnrollHereAsync(MoodleMoveSite site, string courseId, string userName)
        => site.RunAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            await contents.PublishAsync(await contents.GetAsync(courseId, VersionOptions.Latest));
            var users = services.GetRequiredService<UserManager<IUser>>();
            var result = await services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
            {
                CourseId = courseId,
                UserId = await users.GetUserIdAsync(await users.FindByNameAsync(userName)),
                Source = LearningConstants.EnrollmentSources.Manual,
            });

            Assert.True(result.Succeeded, result.ErrorCode);

            return true;
        });

    // The learner opens the course here, which changes their progress.
    private static Task<bool> OpenHereAsync(MoodleMoveSite site, string courseId, string userName)
        => site.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var users = services.GetRequiredService<UserManager<IUser>>();
            var userId = await users.GetUserIdAsync(await users.FindByNameAsync(userName));
            var enrollment = await session.Query<Enrollment, EnrollmentIndex>(index => index.UserId == userId && index.CourseId == courseId, collection: LearningConstants.CollectionName).FirstOrDefaultAsync();
            var progress = await session.Query<EnrollmentProgress, EnrollmentProgressIndex>(index => index.EnrollmentId == enrollment.ItemId, collection: LearningConstants.CollectionName).FirstOrDefaultAsync();

            var course = await services.GetRequiredService<IContentManager>().GetAsync(courseId, VersionOptions.Latest);
            var outline = await services.GetRequiredService<ICourseStructureService>().GetLatestOutlineAsync(course);

            progress.Items.Add(new CourseItemProgress { ContentItemId = outline.Entries[0].Item.ContentItemId, State = CourseItemState.InProgress });
            await session.SaveAsync(progress, collection: LearningConstants.CollectionName);

            return true;
        });

    // What a course grades, as "item weight group".
    private static Task<List<string>> GetGradingAsync(MoodleMoveSite site, string title)
        => site.RunAsync(async services =>
        {
            var course = await services.GetRequiredService<ISession>().Query<ContentItem, ContentItemIndex>(index => index.DisplayText == title && index.Latest).FirstOrDefaultAsync();
            var outline = await services.GetRequiredService<ICourseStructureService>().GetLatestOutlineAsync(course);
            var groups = course.Get<CoursePart>(nameof(CoursePart)).GradeCategories.ToDictionary(group => group.Id, group => group.Name);

            Assert.DoesNotContain(outline.Entries, entry => entry.Item.Has<CourseworkPart>() && entry.Required && entry.Item.DisplayText is not "Fire drill");

            return outline.Entries
                .Where(entry => entry.Part.Gradable)
                .Select(entry => $"{entry.Item.DisplayText} {entry.Part.Weight.ToString("0.##", CultureInfo.InvariantCulture)} {groups.GetValueOrDefault(entry.Part.GradeCategoryId ?? string.Empty)}".TrimEnd())
                .Order(StringComparer.Ordinal)
                .ToList();
        });

    private static Task<List<string>> GetGradesAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var contents = services.GetRequiredService<IContentManager>();
            var grades = new List<string>();

            foreach (var enrollment in await services.GetRequiredService<ISession>().Query<Enrollment, EnrollmentIndex>(collection: LearningConstants.CollectionName).ListAsync())
            {
                if (enrollment.Grade is { } grade)
                {
                    grades.Add($"{(await contents.GetAsync(enrollment.CourseId, VersionOptions.Latest)).DisplayText}, {(await users.FindByIdAsync(enrollment.UserId)).UserName} {grade.ToString("0.00", CultureInfo.InvariantCulture)}");
                }
            }

            return grades.Order(StringComparer.Ordinal).ToList();
        });

    // The one enrollment this site made has the time of the test.
    private static string HereWithoutDate(string line)
        => line[..line.IndexOf(LearningConstants.EnrollmentSources.Manual, StringComparison.Ordinal)] + LearningConstants.EnrollmentSources.Manual + " | ";

    private static string WithoutPercent(string line)
        => line[..line.LastIndexOf(' ')].TrimEnd();

    private static IEnumerable<string> ToCompletedActivities(string line)
    {
        var who = line[..line.IndexOf(':', StringComparison.Ordinal)];

        // Grades without an activity are completed items too, in the section of their own.
        return line[(line.LastIndexOf('|') + 1)..]
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(item => item.Contains("=Completed", StringComparison.Ordinal) && !item.StartsWith("Test ", StringComparison.Ordinal) && !item.StartsWith("Practical", StringComparison.Ordinal))
            .Select(item => $"{who}, {string.Join(' ', item.Replace("=Completed", string.Empty, StringComparison.Ordinal).Split(' ').TakeWhile(word => !word.StartsWith("2025", StringComparison.Ordinal)))} {item.Split(' ').First(word => word.StartsWith("2025", StringComparison.Ordinal))}");
    }

    // The states that follow from the rows of the lab, worked out apart from the code under test.
    private static List<string> GetStates(JsonDocument expected)
    {
        var completed = expected.RootElement.GetProperty("courseCompletions").EnumerateArray()
            .ToDictionary(row => (Text(row, "course"), Person(row)), row => Text(row, "timecompleted").TrimEnd('Z'));

        return expected.RootElement.GetProperty("enrolments").EnumerateArray()
            .Where(row => !_teachers.Contains(Text(row, "person")))
            .GroupBy(row => (Course: Text(row, "course"), Person: Person(row)))
            .Select(person =>
            {
                var open = person.Where(row => Text(row, "suspended") == "0" && Text(row, "closed") == "0").ToList();
                var isEnded = open.TrueForAll(row => Text(row, "timeend") is { } end && DateTime.Parse(end, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal) < DateTime.UtcNow);
                var state = completed.TryGetValue(person.Key, out var date) ? $"Completed {date}" : open.Count == 0 ? "Suspended" : isEnded ? "Expired" : "Active";

                return $"{CourseName(person.Key.Course)}, {person.Key.Person}: {state}";
            })
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static IEnumerable<string> GetCompletedActivities(JsonDocument expected)
        => expected.RootElement.GetProperty("activityCompletions").EnumerateArray()
            .Select(row => $"{CourseName(Text(row, "course"))}, {Person(row)}, {Text(row, "activity")} {Text(row, "timemodified").TrimEnd('Z')}")
            .Order(StringComparer.Ordinal);

    private static string Person(JsonElement row)
        => Text(row, "person") is Merged ? MergedInto : Text(row, "person");

    private static string CourseName(string shortName)
        => shortName switch { "FIRE" => "Fire safety", _ => "Forklift basics" };

    private static string Text(JsonElement row, string name)
        => row.GetProperty(name).GetString();
}
