using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// What the import makes of the backups of real Moodle 4.1, 4.5 and 5.3 sites. Each test holds a defect the lab found.
/// </summary>
public sealed class MoodleLabBackupTests
{
    public static TheoryData<string> Versions => MoodleLabBackups.Versions;

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task EveryKindOfActivity_IsReadInItsPlace(string version)
    {
        // Act
        var backup = await MoodleLabBackups.ReadAsync(version, "FORK-1");

        // Assert
        Assert.StartsWith(version, backup.Release, StringComparison.Ordinal);
        Assert.Equal("FORK-1", backup.Course.ShortName);
        Assert.Equal(
            ["assign", "choice", "feedback", "feedback", "forum", "glossary", "label", "page", "page", "quiz", "scorm", "url"],
            backup.Activities.Where(activity => activity.ModuleName is not ("qbank" or "customcert")).Select(activity => activity.ModuleName).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task OnlyWhatTheSiteHasNoPlaceFor_IsReported(string version)
    {
        // Act
        var lost = Lost(await MoodleLabBackups.ReadAsync(version, "ALL"));

        // Assert: a question bank is a place where Moodle 5 keeps questions, not an activity the import lost.
        foreach (var kind in new[] { "book", "folder", "lesson", "wiki", "database", "workshop", "external tool" })
        {
            Assert.Single(lost, message => message.Contains($"the {kind} \"", StringComparison.Ordinal));
        }

        Assert.DoesNotContain(lost, message => message.Contains("question bank", StringComparison.OrdinalIgnoreCase) || message.Contains("qbank", StringComparison.Ordinal));
        Assert.DoesNotContain(lost, message => message.Contains("subsection", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(lost, message => message.Contains(" a embedded", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task ASubsection_IsASection_RightAfterTheOneItWasIn(string version)
    {
        // Act
        var backup = await MoodleLabBackups.ReadAsync(version, "SUB");

        // Assert
        var subsections = backup.Sections.Where(section => section.SubsectionId is not null).ToList();
        Assert.NotEmpty(subsections);
        Assert.All(subsections, section => Assert.NotSame(backup.Sections[0], section));
        Assert.DoesNotContain(Lost(backup), message => message.Contains("subsection", StringComparison.OrdinalIgnoreCase));

        // It doesn't come after every other section, where Moodle numbers it.
        Assert.NotSame(backup.Sections[^1], subsections[0]);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task AFeedbackNumber_IsANumberQuestion_WithItsBounds(string version)
    {
        // Arrange
        var backup = await MoodleLabBackups.ReadAsync(version, "FORK-1");
        var feedback = backup.Activities.First(activity => activity.ModuleName == "feedback" && activity.Name == "Anonymous feedback");

        // Act
        var question = Assert.Single(MoodleSurveys.FromFeedback(feedback).Questions, question => question.Text == "How many hours did it take?");

        // Assert
        Assert.Equal(MoodleSurveyQuestionKind.Number, question.Kind);
        Assert.NotNull(question.Max);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task ACourseThatCompletesOnCriteria_AsksOnlyForTheActivitiesTheyName(string version)
    {
        // Arrange
        var backup = await MoodleLabBackups.ReadAsync(version, "FORK-1");
        var named = backup.Course.CompletionCriteria
            .Where(criterion => criterion.ModuleId is not null)
            .Select(criterion => criterion.ModuleId)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Act
        var required = backup.Activities
            .Where(activity => MoodleCompletion.IsRequired(backup, activity))
            .Select(activity => activity.ModuleId)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.NotEmpty(backup.Course.CompletionCriteria);
        Assert.Equal(named, required);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task AQuestion_KeepsThePointsItsQuizGivesIt_AndItsIdOnTheNextImport(string version)
    {
        // Arrange
        var first = await MoodleLabBackups.ReadAsync(version, "FORK-1");
        var again = await MoodleLabBackups.ReadAsync(version, "FORK-1");

        // Act
        var questions = Questions(first);

        // Assert: the essay counts for two points of the quiz and every other question for one.
        Assert.Equal([1m, 1m, 1m, 1m, 1m, 2m], questions.Select(question => question.Scoring.Points));
        Assert.Equal(
            questions.SelectMany(question => question.Choices).Select(choice => choice.Id),
            Questions(again).SelectMany(question => question.Choices).Select(choice => choice.Id));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task ARandomQuestion_DrawsFromItsCategory(string version)
    {
        // Arrange
        var backup = await MoodleLabBackups.ReadAsync(version, "ALL");
        var quiz = Assert.Single(backup.Activities, activity => activity.ModuleName == "quiz");

        // Act
        var random = Assert.Single(quiz.Slots, slot => slot.RandomCategoryId is not null);

        // Assert
        Assert.NotEmpty(backup.RandomCategories(random));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task ReadingAContentBackup_LeavesPeoplesRecordsOut(string version)
    {
        // Act
        var backup = await MoodleLabBackups.ReadAsync(version, "FORK-1");

        // Assert
        Assert.DoesNotContain(
            backup.Activities.SelectMany(activity => activity.Records.Keys),
            name => name is "attempt" or "submission" or "completed" or "discussion" or "entry" or "sco_track");
    }

    private static List<global::CrestApps.OrchardCore.Surveys.Models.SurveyQuestion> Questions(MoodleBackup backup)
    {
        var quiz = Assert.Single(backup.Activities, activity => activity.ModuleName == "quiz");

        return quiz.Slots
            .Where(slot => slot.RandomCategoryId is null)
            .Select(slot => MoodleSurveyQuestions.Map(backup, backup.FindQuestion(slot.BankEntryId), slot.MaxMark))
            .ToList();
    }

    private static List<string> Lost(MoodleBackup backup)
    {
        var error = MoodleCourseRows.Columns.ToList().IndexOf(MoodleColumns.Error);

        return MoodleCourseRows.Write(backup, "token", MoodleTestLocalizer.Create())
            .Select(row => row[error])
            .Where(message => !string.IsNullOrEmpty(message))
            .ToList();
    }
}
