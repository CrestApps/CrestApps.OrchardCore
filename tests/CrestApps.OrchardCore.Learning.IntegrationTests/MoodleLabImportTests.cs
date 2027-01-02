using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The course backups real Moodle 4.1, 4.5 and 5.3 sites made, imported on a running site: every version gives the same
/// course.
/// </summary>
[Collection(LearningSiteCollection.Name)]
public sealed class MoodleLabImportTests
{
    private readonly LearningSiteFixture _fixture;

    public MoodleLabImportTests(LearningSiteFixture fixture)
    {
        _fixture = fixture;
    }

    public static TheoryData<string> Versions => MoodleLabBackups.Versions;

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task ACourseOfARealSite_ComesOverTheSameFromEveryVersion(string version)
    {
        // Arrange
        var source = (await MoodleLabBackups.ReadAsync(version, "FORK-1")).CourseSource;

        // Act
        var entry = await ImportAsync(version, "FORK-1");
        var (course, items) = await CourseAsync(source);

        // Assert: nothing is lost but what the site has no place for.
        var lost = Errors(entry);
        Assert.Contains(lost, message => message.Contains("the forum \"Questions and answers\"", StringComparison.Ordinal));
        Assert.Contains(lost, message => message.Contains("the glossary \"Forklift words\"", StringComparison.Ordinal));
        Assert.Contains("the question \"Short answer\"", Assert.Single(lost, message => message.Contains("question \"", StringComparison.Ordinal)), StringComparison.Ordinal);

        Assert.Equal("Forklift basics", course.DisplayText);
        Assert.Equal(
            ["A label", "Anonymous feedback", "Before you drive", "Course feedback", "Forklift quiz", "Hidden page", "Inspection report", "Load limits package", "Maker's manual", "Pick a training day"],
            items.Select(item => item.ContentType == LearningConstants.ContentTypes.TextBlock ? "A label" : item.DisplayText).Order(StringComparer.Ordinal));

        // What gives points in Moodle counts toward the course grade.
        Assert.Equal(
            ["Forklift quiz", "Inspection report", "Load limits package"],
            items.Where(item => item.Get<CourseItemPart>(nameof(CourseItemPart)).Gradable).Select(item => item.DisplayText).Order(StringComparer.Ordinal));

        // The number a learner types is a number, and the quiz keeps its points and its six questions.
        var feedback = await SurveyAsync(items.Single(item => item.DisplayText == "Anonymous feedback"));
        Assert.Contains(Questions(feedback), question => question.Title == "How many hours did it take?" && question.ControlType == SurveyControlNames.Number);

        var quiz = Questions(await SurveyAsync(items.Single(item => item.DisplayText == "Forklift quiz")));
        Assert.Equal([1m, 1m, 1m, 1m, 1m, 2m], quiz.Select(question => question.Scoring.Points));
        Assert.Contains(quiz, question => question.ControlType == SurveyControlNames.Matching && question.Choices.Count == 3);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task AQuizWithEveryKindOfQuestion_KeepsAllTheSiteHasAKindFor(string version)
    {
        // Arrange
        var source = (await MoodleLabBackups.ReadAsync(version, "ALL")).CourseSource;

        // Act
        var entry = await ImportAsync(version, "ALL");
        var (_, items) = await CourseAsync(source);

        // Assert
        var refused = Errors(entry).Where(message => message.Contains("the question \"", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(refused);
        Assert.All(refused, message => Assert.Contains("no question type for", message, StringComparison.Ordinal));

        var survey = await SurveyAsync(items.Single(item => item.ContentType == AssessmentsConstants.ContentTypes.Quiz));
        Assert.Contains(survey.Draft.Pages.SelectMany(page => page.Pools), pool => pool.BankDraws.Count > 0);
    }

    [Theory]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task ACourseWithSubsections_KeepsTheirItemsInPlace(string version)
    {
        // Arrange
        var backup = await MoodleLabBackups.ReadAsync(version, "SUB");

        // Act
        var entry = await ImportAsync(version, "SUB");
        var (course, _) = await CourseAsync(backup.CourseSource);

        // Assert
        Assert.DoesNotContain(Errors(entry), message => message.Contains("subsection", StringComparison.OrdinalIgnoreCase));

        var names = course.Get<CourseOutlinePart>(nameof(CourseOutlinePart)).Sections.Select(section => section.Id).ToList();
        var expected = backup.Sections.Select(section => "moodle-" + section.Id).Where(names.Contains).ToList();
        Assert.Contains(backup.Sections, section => section.SubsectionId is not null && names.Contains("moodle-" + section.Id));
        Assert.Equal(expected, names);
    }

    private async Task<ContentTransferEntry> ImportAsync(string version, string course)
    {
        var file = await File.ReadAllBytesAsync(MoodleLabBackups.PathOf(version, course), TestContext.Current.CancellationToken);

        return await MoodleImports.ImportAsync(_fixture, file);
    }

    private static List<string> Errors(ContentTransferEntry entry)
        => [.. entry.GetOrCreate<ImportFileProcessStatsPart>().ErrorMessages.Values];

    private static List<SurveyQuestion> Questions(Survey survey)
        => [.. survey.Draft.Pages.SelectMany(page => page.Questions)];

    private Task<(ContentItem Course, List<ContentItem> Items)> CourseAsync(string source)
        => _fixture.InTenantAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var course = await session.Query<ContentItem, Core.Indexes.LearningSourceIndex>(index => index.SourceIdentifier == source && index.ContentType == LearningConstants.ContentTypes.Course)
                .FirstOrDefaultAsync();

            Assert.NotNull(course);

            var ids = course.Get<CourseOutlinePart>(nameof(CourseOutlinePart)).Sections.SelectMany(section => section.Items).Select(item => item.ContentItemId);

            return (course, (await services.GetRequiredService<IContentManager>().GetAsync(ids, VersionOptions.Latest)).ToList());
        });

    private Task<Survey> SurveyAsync(ContentItem item)
        => _fixture.InTenantAsync(async services => await services.GetRequiredService<ISurveyManager>()
            .FindByIdAsync(LearningSurveyTestSupport.SurveyIdOf(item)));
}
