using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// The records in the course backups of the test lab are the ones its Moodle sites hold, on every version.
/// </summary>
public sealed class MoodleBackupRecordSourceTests
{
    private static readonly string[] _courses = ["ALL", "FIRE", "FORK-1", "NEXT", "VAN"];

    public static TheoryData<string> Versions => MoodleLabBackups.Versions;

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task People_AreReadOnce_HoweverManyOfTheirCoursesAreInTheFiles(string version)
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, version, _courses);

        // Act
        var people = await ReadAsync(source, MoodleTables.Users);
        var fields = (await ReadAsync(source, MoodleTables.UserInfoData)).ToLookup(field => field.Get("userid"));

        // Assert
        Assert.Equal(people.Count, people.DistinctBy(person => person.Id).Count());

        var names = people.Select(person => person.Get("username")).ToHashSet();
        Assert.Superset(new HashSet<string> { "ada", "bruno", "chen", "dora", "jo", "kai" }, names);

        var expected = MoodleLabAnswers.Rows("people").Where(row => names.Contains(row["username"].ToString())).ToList();
        Assert.Equal(expected.Count, people.Count);
        Assert.Equal(
            MoodleLabAnswers.Lines(expected, "username", "firstname", "lastname", "email", "auth", "lang", "timezone", "country", "city"),
            Lines(people, person => [person.Get("username"), person.Get("firstname"), person.Get("lastname"), person.Get("email"), person.Get("auth"), person.Get("lang"), person.Get("timezone"), person.Get("country"), person.Get("city")]));

        var ada = people.Single(person => person.Get("username") == "ada");
        Assert.Equal(["department=Warehouse", "hired=1701172800", "staffid=W-001"], fields[ada.Id].Select(field => $"{field.Get("shortname")}={field.Get("data")}").Order(StringComparer.Ordinal));
        Assert.All(people, person => Assert.Null(person.Get("password")));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task Enrolments_CompletionsAndGrades_AreTheOnesOfTheSite(string version)
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, version, _courses);
        var courses = (await ReadAsync(source, MoodleTables.Courses)).ToDictionary(course => course.Id, course => course.Get("shortname"));
        var people = (await ReadAsync(source, MoodleTables.Users)).ToDictionary(person => person.Id, person => person.Get("username"));
        var modules = (await ReadAsync(source, MoodleTables.CourseModules)).ToDictionary(module => module.Id);
        var methods = (await ReadAsync(source, MoodleTables.EnrolmentMethods)).ToDictionary(method => method.Id);
        var items = (await ReadAsync(source, MoodleTables.GradeItems)).ToDictionary(item => item.Id);

        // Act
        var enrolments = await ReadAsync(source, MoodleTables.Enrolments);
        var activities = await ReadAsync(source, MoodleTables.CourseModuleCompletions);
        var completions = (await ReadAsync(source, MoodleTables.CourseCompletions)).Where(completion => completion.GetTimeUtc("timecompleted") is not null);
        var grades = await ReadAsync(source, MoodleTables.Grades);

        // Assert
        Assert.Equal(
            MoodleLabAnswers.Lines("enrolments", "course", "person", "method", "suspended", "timestart", "timeend"),
            Lines(enrolments, enrolment => [courses[enrolment.Get("courseid")], people[enrolment.Get("userid")], methods[enrolment.Get("enrolid")].Get("enrol"), enrolment.Get("status"), Time(enrolment, "timestart"), Time(enrolment, "timeend")]));
        Assert.Equal(
            MoodleLabAnswers.Lines("activityCompletions", "course", "type", "activity", "person", "state", "timemodified"),
            Lines(activities, state => [courses[state.Get("courseid")], modules[state.Get("coursemoduleid")].Get("modulename"), modules[state.Get("coursemoduleid")].Get("name"), people[state.Get("userid")], state.Get("completionstate"), Time(state, "timemodified")]));
        Assert.Equal(
            MoodleLabAnswers.Lines("courseCompletions", "course", "person", "timecompleted"),
            Lines(completions, completion => [courses[completion.Get("course")], people[completion.Get("userid")], Time(completion, "timecompleted")]));
        Assert.Equal(
            MoodleLabAnswers.Lines("grades", "course", "kind", "item", "person", "rawgrade", "finalgrade", "grademax", "overridden", "excluded", "feedback"),
            Lines(
                grades.Where(grade => grade.GetDecimal("finalgrade") is not null || grade.GetDecimal("rawgrade") is not null || grade.Get("feedback") is not null),
                grade =>
                {
                    var item = items[grade.Get("itemid")];

                    return [courses[item.Get("courseid")], item.Get("itemtype"), item.Get("itemname"), people[grade.Get("userid")], Number(grade, "rawgrade"), Number(grade, "finalgrade"), Number(item, "grademax"), Flag(grade, "overridden"), Flag(grade, "excluded"), grade.Get("feedback")];
                }));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task AttemptsTracksSubmissionsAndAnswers_AreTheOnesOfTheSite(string version)
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, version, _courses);
        var people = (await ReadAsync(source, MoodleTables.Users)).ToDictionary(person => person.Id, person => person.Get("username"));
        var quizzes = (await ReadAsync(source, MoodleTables.Quizzes)).ToDictionary(quiz => quiz.Id, quiz => quiz.Get("name"));
        var scos = (await ReadAsync(source, MoodleTables.PackageScos)).ToDictionary(sco => sco.Id, sco => sco.Get("identifier"));
        var options = (await ReadAsync(source, MoodleTables.ChoiceOptions)).ToDictionary(option => option.Id, option => option.Get("text"));
        var items = (await ReadAsync(source, MoodleTables.FeedbackItems)).ToDictionary(item => item.Id, item => item.Get("name"));
        var feedbacks = (await ReadAsync(source, MoodleTables.Feedbacks)).ToDictionary(feedback => feedback.Id, feedback => feedback.Get("name"));

        // Act
        var attempts = await ReadAsync(source, MoodleTables.QuizAttempts);
        var questions = (await ReadAsync(source, MoodleTables.QuestionAttempts)).ToLookup(question => question.Get("quizattemptid"));
        var steps = (await ReadAsync(source, MoodleTables.QuestionAttemptSteps)).ToLookup(step => step.Get("questionattemptid"));
        var tracks = await ReadAsync(source, MoodleTables.PackageTracks);
        var submissions = await ReadAsync(source, MoodleTables.Submissions);
        var texts = (await ReadAsync(source, MoodleTables.SubmissionTexts)).ToDictionary(text => text.Id, text => text.Get("onlinetext"));
        var answers = await ReadAsync(source, MoodleTables.ChoiceAnswers);
        var completed = await ReadAsync(source, MoodleTables.FeedbackCompletions);
        var values = await ReadAsync(source, MoodleTables.FeedbackValues);

        // Assert
        Assert.Equal(
            MoodleLabAnswers.Lines("quizAttempts", "quiz", "person", "attempt", "state", "timestart", "timefinish", "sumgrades"),
            Lines(attempts, attempt => [quizzes[attempt.Get("quiz")], people[attempt.Get("userid")], attempt.Get("attempt"), attempt.Get("state"), Time(attempt, "timestart"), Time(attempt, "timefinish"), Number(attempt, "sumgrades")]));
        Assert.Equal(
            [.. MoodleLabAnswers.Rows("quizAttempts")
                .SelectMany(attempt => attempt["questions"].AsArray().Select(question => MoodleLabAnswers.Line([attempt["person"].ToString(), attempt["attempt"].ToString(), question["slot"].ToString(), Answer(question["responsesummary"]?.ToString()), question["state"].ToString()])))
                .Order(StringComparer.Ordinal)],
            attempts
                .SelectMany(attempt => questions[attempt.Id].Select(question => MoodleLabAnswers.Line([people[attempt.Get("userid")], attempt.Get("attempt"), question.Get("slot"), Answer(question.Get("responsesummary")), steps[question.Id].MaxBy(step => step.GetNumber("sequencenumber")).Get("state")])))
                .Order(StringComparer.Ordinal));
        Assert.Equal(
            MoodleLabAnswers.Lines("packageTracks", "person", "attempt", "sco", "element", "value"),
            Lines(tracks, track => [people[track.Get("userid")], track.Get("attempt"), scos[track.Get("scoid")], track.Get("element"), track.Get("value")]));
        Assert.Equal(
            MoodleLabAnswers.Lines("submissions", "person", "attempt", "status", "latest", "timemodified", "onlinetext"),
            Lines(submissions, submission => [people[submission.Get("userid")], submission.Get("attemptnumber"), submission.Get("status"), submission.Get("latest"), Time(submission, "timemodified"), texts.GetValueOrDefault(submission.Id)]));
        Assert.Equal(
            MoodleLabAnswers.Lines("choiceAnswers", "person", "answer", "timemodified"),
            Lines(answers, answer => [people[answer.Get("userid")], options[answer.Get("optionid")], Time(answer, "timemodified")]));
        Assert.Equal(MoodleLabAnswers.Rows("surveyAnswers").Count(), completed.Count);
        Assert.Equal(
            [.. MoodleLabAnswers.Rows("surveyAnswers")
                .SelectMany(form => form["answers"].AsArray().Select(answer => MoodleLabAnswers.Line([form["form"].ToString(), answer["question"].ToString(), answer["value"].ToString()])))
                .Order(StringComparer.Ordinal)],
            values.Select(value => MoodleLabAnswers.Line([feedbacks[completed.Single(form => form.Id == value.Get("completed")).Get("feedback")], items[value.Get("item")], value.Get("value")])).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task GroupsStaffAndFiles_AreRead(string version)
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, version, _courses);
        var courses = (await ReadAsync(source, MoodleTables.Courses)).ToDictionary(course => course.Id, course => course.Get("shortname"));
        var people = (await ReadAsync(source, MoodleTables.Users)).ToDictionary(person => person.Id, person => person.Get("username"));
        var roles = (await ReadAsync(source, MoodleTables.Roles)).ToDictionary(role => role.Id, role => role.Get("shortname"));
        var groups = (await ReadAsync(source, MoodleTables.Groups)).ToDictionary(group => group.Id, group => group.Get("name"));

        // Act
        var members = await ReadAsync(source, MoodleTables.GroupMembers);
        var assignments = (await ReadAsync(source, MoodleTables.RoleAssignments)).Where(assignment => assignment.Get("contextlevel") == "50");
        var files = await ReadAsync(source, MoodleTables.Files);
        var submitted = files.Single(file => file.Get("component") == "assignsubmission_file" && file.Get("filename") == "ada report.txt");
        await using var content = await source.OpenFileAsync(submitted.Get("contenthash"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Morning shift | ada", "Morning shift | bruno"], Lines(members, member => [groups[member.Get("groupid")], people[member.Get("userid")]]));
        Assert.Equal(
            MoodleLabAnswers.Lines(MoodleLabAnswers.Rows("roles").Where(role => role["level"].ToString() == "50"), "role", "person", "place").Distinct(),
            Lines(assignments, assignment => [roles[assignment.Get("roleid")], people[assignment.Get("userid")], courses[assignment.Get("instanceid")]]).Distinct());
        Assert.Equal(41, content.Length);
        Assert.Null(await source.OpenFileAsync("../../../etc/passwd", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ABackupWithoutPeople_SaysSo_AndStillHasItsContent()
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, "4.5", ["FORK-1"], ("users", "0"));

        // Assert
        Assert.False(source.HasPeople);
        Assert.Equal(MoodleCoursePeople.NotIncluded, Assert.Single(source.Courses).People);
        Assert.DoesNotContain(MoodleTables.Users, source.Tables);
        Assert.Empty(await ReadAsync(source, MoodleTables.Users));
        Assert.NotEmpty(await ReadAsync(source, MoodleTables.CourseModules));
        Assert.True((await source.ReadCourseAsync(source.Courses[0].Id, TestContext.Current.CancellationToken)).Succeeded);
    }

    [Fact]
    public async Task AnAnonymizedBackup_IsRecognized_AndItsPeopleAreLeftOut()
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, "4.5", ["FORK-1", "FIRE"], ("anonymize", "1"));

        // Assert
        Assert.False(source.HasPeople);
        Assert.All(source.Courses, course => Assert.Equal(MoodleCoursePeople.Anonymized, course.People));
        Assert.Empty(await ReadAsync(source, MoodleTables.Enrolments));
    }

    [Fact]
    public async Task BackupsOfTwoSites_AreRefused()
    {
        // Arrange
        using var folder = new TempFolder();
        var first = await ExtractAsync(folder, "4.1", "FIRE");
        var second = await ExtractAsync(folder, "5.3", "FORK-1");

        // Act
        var result = MoodleBackupRecordSource.Open([first, second], new MoodleBackupLimits());

        // Assert
        Assert.Null(result.Source);
        Assert.Equal(MoodleBackupErrors.SeveralSites, result.Error);
    }

    [Fact]
    public async Task OfTwoBackupsOfACourse_TheNewestIsUsed()
    {
        // Arrange
        using var folder = new TempFolder();
        var older = await ExtractAsync(folder, "4.5", "FIRE");
        var newer = await ExtractAsync(folder, "4.5", "FIRE", "again");
        Change(newer, "backup_date", "4102444800");

        // Act
        var result = MoodleBackupRecordSource.Open([older, newer], new MoodleBackupLimits());

        // Assert
        Assert.Equal(new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc), Assert.Single(result.Source.Courses).TakenUtc);
        Assert.Single(result.Older);
    }

    [Fact]
    public async Task WhatNoCourseBackupHas_IsNotAmongItsTables()
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, "4.5", ["FORK-1"]);

        // Assert
        foreach (var table in new[] { MoodleTables.Cohorts, MoodleTables.CohortMembers, MoodleTables.BadgeIssues, MoodleTables.Plans, MoodleTables.PlanTemplates, MoodleTables.Logs })
        {
            Assert.DoesNotContain(table, source.Tables);
            Assert.Equal(0, await source.CountAsync(table, TestContext.Current.CancellationToken));
        }
    }

    private static async Task<MoodleBackupRecordSource> OpenAsync(TempFolder folder, string version, string[] courses, (string Name, string Value)? setting = null)
    {
        var folders = new List<string>();

        foreach (var course in courses)
        {
            var path = await ExtractAsync(folder, version, course);

            if (setting is { } changed)
            {
                var file = Path.Combine(path, "moodle_backup.xml");
                var text = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
                var at = text.IndexOf($"<name>{changed.Name}</name>", StringComparison.Ordinal);
                var from = text.IndexOf("<value>", at, StringComparison.Ordinal) + "<value>".Length;
                var to = text.IndexOf("</value>", from, StringComparison.Ordinal);
                await File.WriteAllTextAsync(file, text[..from] + changed.Value + text[to..], TestContext.Current.CancellationToken);
            }

            folders.Add(path);
        }

        var result = MoodleBackupRecordSource.Open(folders, new MoodleBackupLimits());

        Assert.True(result.Error is null, result.Error + " " + result.ErrorDetail);

        return result.Source;
    }

    private static async Task<string> ExtractAsync(TempFolder folder, string version, string course, string name = null)
    {
        var path = Directory.CreateDirectory(Path.Combine(folder.Path, version + "-" + course + name)).FullName;
        await using var file = File.OpenRead(MoodleLabBackups.PathOf(version, course));
        var result = MoodleBackupReader.ExtractAndRead(file, path, new MoodleBackupLimits(), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, result.Error);

        return path;
    }

    private static void Change(string folder, string element, string value)
    {
        var file = Path.Combine(folder, "moodle_backup.xml");
        var text = File.ReadAllText(file);
        var from = text.IndexOf($"<{element}>", StringComparison.Ordinal) + element.Length + 2;
        var to = text.IndexOf($"</{element}>", from, StringComparison.Ordinal);

        File.WriteAllText(file, text[..from] + value + text[to..]);
    }

    private static async Task<List<MoodleRecord>> ReadAsync(MoodleBackupRecordSource source, string table)
    {
        var records = new List<MoodleRecord>();

        await foreach (var record in source.ReadAsync(table, TestContext.Current.CancellationToken))
        {
            records.Add(record);
        }

        return records;
    }

    private static List<string> Lines(IEnumerable<MoodleRecord> records, Func<MoodleRecord, IEnumerable<string>> values)
        => [.. records.Select(record => MoodleLabAnswers.Line(values(record))).Order(StringComparer.Ordinal)];

    // Moodle writes the pairs of a matching question in the order the learner saw them, which is random.
    private static string Answer(string summary)
        => summary?.Contains(" -> ", StringComparison.Ordinal) == true ? string.Join("; ", summary.Split("; ").Order(StringComparer.Ordinal)) : summary;

    private static string Time(MoodleRecord record, string column) => MoodleLabAnswers.Time(record.GetTimeUtc(column));

    private static string Number(MoodleRecord record, string column) => MoodleLabAnswers.Number(record.GetDecimal(column));

    private static string Flag(MoodleRecord record, string column) => record.GetNumber(column) > 0 ? "1" : "0";
}
