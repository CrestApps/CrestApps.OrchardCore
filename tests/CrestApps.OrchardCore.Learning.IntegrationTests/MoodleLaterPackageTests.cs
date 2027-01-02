using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Html.Models;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The run on a later package of a Moodle site, after a week in which people went on working there.
/// </summary>
public sealed class MoodleLaterPackageTests
{
    private const string Version = "5.3";
    private const string Week = "5.3-week";
    private const string Course = "Forklift basics";

    private static readonly Dictionary<string, string> _answers = new() { ["courses:publish"] = "visible" };

    [Fact]
    public async Task ALaterPackage_BringsOnlyWhatChanged()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-later-package", [".txt"]);
        var source = await site.AddPackageAsync(Version);
        await site.AnswerAsync(source, _answers);
        var first = await site.MoveAsync(source, answerWith: MoodleMoveSite.Answer);

        source = await site.AddPackageAsync(Week, source);

        // Act
        var planned = await site.MoveAsync(source, isDryRun: true);
        var second = await site.MoveAsync(source);
        var third = await site.MoveAsync(source);
        var compared = await site.CompareAsync(source);

        // Assert
        string[] expected =
        [
            "assign_submission 4: Created",
            "course 2: Updated",
            "course_modules 1: Updated",
            "course_modules 2: Updated",
            "course_modules 32: Created",
            "course_published 2: Updated",
            "forum_discussions 2: Created InArchive",
            "forum_posts 3: Created InArchive",
            "grade_grades 38: Created",
            "grade_grades 39: Created",
            "quiz_attempts 6: Created",
            "user 13: Updated",
            "user 15: Created",
            "user_enrolments 22: Created",
        ];

        Assert.Equal(expected, DescribeWritten(second));
        Assert.Equal(expected, DescribeWritten(planned));
        Assert.Empty(DescribeWritten(third));
        Assert.Empty(MoodleMoveSite.Describe(compared.Where(entry => entry.Outcome is ImportOutcome.Conflict or ImportOutcome.Failed)));

        // What was deleted in Moodle is listed, and still here.
        string[] deleted = ["cohort_members:3", "course_modules:10", "user_enrolments:7", "user_enrolments:13"];

        Assert.DoesNotContain(first, IsDeleted);
        Assert.Equal(deleted, second.Where(IsDeleted).Select(entry => entry.SourceId));
        Assert.All(second.Where(IsDeleted), entry => Assert.False(string.IsNullOrEmpty(entry.Label), entry.SourceId));
        Assert.Equal(deleted, planned.Where(IsDeleted).Select(entry => entry.SourceId));
        Assert.Equal(deleted, third.Where(IsDeleted).Select(entry => entry.SourceId));
        Assert.Contains("Maker's manual", await GetItemsAsync(site));
        Assert.Contains("New this week", await GetItemsAsync(site));

        // The new question is asked from now on.
        Assert.Contains("What is pi to two digits?", await GetQuestionsAsync(site));
    }

    [Fact]
    public async Task ALaterPackage_LeavesAloneWhatSomebodyChangedHere()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-later-package-edited", [".txt"]);
        var source = await site.AddPackageAsync(Version);

        await site.AnswerAsync(source, _answers);
        await site.MoveAsync(source, answerWith: MoodleMoveSite.Answer);
        await ChangeAsync(site, Course, course => course.Alter<CoursePart>(part => part.Summary = "Written here."));
        await ChangeAsync(site, "Before you drive", page => page.Alter<HtmlBodyPart>(part => part.Html = "<p>Written here.</p>"));
        await site.RunAsync(async services =>
        {
            var quiz = await FindAsync(services, "Forklift quiz");
            var surveys = services.GetRequiredService<ISurveyManager>();
            var survey = await surveys.FindByIdAsync(quiz.GetOrCreate<QuizPart>().SurveyId, TestContext.Current.CancellationToken);

            survey.Draft.Pages[0].Questions[0].Title = "Written here.";
            await surveys.UpdateAsync(survey, cancellationToken: TestContext.Current.CancellationToken);

            await services.GetRequiredService<IContentManager>().RemoveAsync(await FindAsync(services, "Pick a training day"));

            return true;
        });
        source = await site.AddPackageAsync(Week, source);

        // Act
        var second = await site.MoveAsync(source);
        var third = await site.MoveAsync(source);

        // Assert
        string[] conflicts =
        [
            "course 2: Conflict ChangedHere",
            "course_modules 1: Conflict ChangedHere",
            "course_modules 2: Conflict ChangedHere",
            "course_modules 7: Conflict DeletedHere",
        ];

        Assert.Equal(conflicts, MoodleMoveSite.Describe(second.Where(entry => entry.Outcome == ImportOutcome.Conflict), MoodleTables.Courses, MoodleTables.CourseModules));
        Assert.Equal(conflicts, MoodleMoveSite.Describe(third.Where(entry => entry.Outcome == ImportOutcome.Conflict), MoodleTables.Courses, MoodleTables.CourseModules));
        Assert.Empty(MoodleMoveSite.Describe(second.Where(entry => entry.Outcome == ImportOutcome.Failed)));
        Assert.Equal("Written here.", await ReadAsync(site, Course, course => course.GetOrCreate<CoursePart>().Summary));
        Assert.Equal("<p>Written here.</p>", await ReadAsync(site, "Before you drive", page => page.GetOrCreate<HtmlBodyPart>().Html));
        Assert.Contains("Written here.", await site.RunAsync(async services =>
            (await services.GetRequiredService<ISurveyManager>().FindByIdAsync((await FindAsync(services, "Forklift quiz")).GetOrCreate<QuizPart>().SurveyId, TestContext.Current.CancellationToken)).Draft.Pages[0].Questions.Select(question => question.Title)));

        // What is new in Moodle joined the course all the same, and what was deleted here did not come back.
        var items = await GetItemsAsync(site);

        Assert.Contains("New this week", items);
        Assert.DoesNotContain("Pick a training day", items);
    }

    [Fact]
    public async Task ABankQuestion_ThatSomebodyChangedHere_IsKept()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-later-bank");

        await site.MoveAsync(await site.AddSourceAsync(("course", Backup("First in Moodle.", "Second in Moodle."))), answerWith: MoodleMoveSite.Answer);
        await site.RunAsync(async services =>
        {
            var question = (await ReadQuestionsAsync(services)).Single(question => question.Question.Title == "Second in Moodle.");

            question.Question.Title = "Second, written here.";

            return (await services.GetRequiredService<IQuestionBankManager>().SaveQuestionAsync(question, isNew: false, TestContext.Current.CancellationToken)).Succeeded;
        });

        // Act
        await site.MoveAsync(await site.AddSourceAsync(("course", Backup("First, later in Moodle.", "Second, later in Moodle."))));

        // Assert
        Assert.Equal(
            [("First, later in Moodle.", 2), ("Second, written here.", 2)],
            await site.RunAsync(async services => (await ReadQuestionsAsync(services)).Select(question => (question.Question.Title, question.Revision)).Order().ToList()));

        static Stream Backup(string first, string second)
            => new MemoryStream(new MoodleBackupBuilder(900, "Course with a random quiz")
                .Section(101, 1, "Basics")
                .Quiz(101, 205, "Quiz", [new QuizSlot(0, RandomCategoryId: 40)])
                .Questions(40, "Bank", Question.TrueFalse(301, first, true), Question.TrueFalse(302, second, false))
                .BuildZip());

        static async Task<List<BankQuestion>> ReadQuestionsAsync(IServiceProvider services)
            => [.. await services.GetRequiredService<ICatalog<BankQuestion>>().GetAllAsync(TestContext.Current.CancellationToken)];
    }

    private static bool IsDeleted(ImportLedgerEntry entry)
        => entry.SourceKind == MoodleLedgerKinds.DeletedRecords;

    private static IEnumerable<string> DescribeWritten(IEnumerable<ImportLedgerEntry> entries)
        => MoodleMoveSite.Describe(entries.Where(entry => entry.Outcome is not (ImportOutcome.Unchanged or ImportOutcome.NotCarried or ImportOutcome.Matched)));

    private static Task<bool> ChangeAsync(MoodleMoveSite site, string title, Action<ContentItem> change)
        => site.RunAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var draft = await contents.GetAsync((await FindAsync(services, title)).ContentItemId, VersionOptions.DraftRequired);

            change(draft);
            await contents.UpdateAsync(draft);
            await contents.PublishAsync(draft);

            return true;
        });

    private static Task<T> ReadAsync<T>(MoodleMoveSite site, string title, Func<ContentItem, T> read)
        => site.RunAsync(async services => read(await FindAsync(services, title)));

    // The published items of the course, in the order learners see them.
    private static Task<List<string>> GetItemsAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var course = await contents.GetAsync((await FindAsync(services, Course)).ContentItemId, VersionOptions.Published);
            var titles = new List<string>();

            foreach (var item in course.GetOrCreate<CourseOutlinePart>().Sections.SelectMany(section => section.Items))
            {
                titles.Add((await contents.GetAsync(item.ContentItemId, VersionOptions.Published))?.DisplayText);
            }

            return titles;
        });

    private static Task<List<string>> GetQuestionsAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var survey = await services.GetRequiredService<ISurveyManager>().FindByIdAsync((await FindAsync(services, "Forklift quiz")).GetOrCreate<QuizPart>().SurveyId, TestContext.Current.CancellationToken);
            var version = await services.GetRequiredService<ISurveyVersionCache>().GetPublishedAsync(survey, TestContext.Current.CancellationToken);

            return version.Definition.Pages.SelectMany(page => page.Questions).Select(question => question.Title).ToList();
        });

    // The lab has a second course of the same name.
    private static async Task<ContentItem> FindAsync(IServiceProvider services, string title)
        => (await services.GetRequiredService<ISession>()
            .Query<ContentItem, ContentItemIndex>(index => index.DisplayText == title && index.Latest)
            .ListAsync(TestContext.Current.CancellationToken))
            .Single(item => !item.TryGet<CoursePart>(out var course) || course.Code == "FL1");
}
