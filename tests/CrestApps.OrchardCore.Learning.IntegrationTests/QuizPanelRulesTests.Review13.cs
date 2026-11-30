using System.Net;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.Surveys;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// Review 13: an anonymous quiz submitted without the learner's request is recorded when their access ends, not only on
/// their next visit (R4); a copied quiz keeps its access code (R10); and "Attempt Again" over an attempt whose time ran
/// out ends that attempt and starts a new one, while an attempt still inside its grace period is continued (R11).
/// </summary>
public sealed partial class QuizPanelRulesTests
{
    [Fact]
    public async Task R4_AnAnonymousQuizCompletedWithoutTheLearner_IsRecordedWhenTheirAccessEnds()
    {
        // Arrange: an anonymous quiz the learner completed, whose completion never reached their progress (as when the
        // deadline task submits it), and who never comes back before their access ends.
        var setup = await _fixture.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = await NewCourseAsync(contentManager, "Anonymous quiz upkeep");
            var quiz = await NewItemAsync(contentManager, course, AssessmentsConstants.ContentTypes.Quiz, "Moons quiz", CompletionModes.Submitted);

            quiz.Alter<QuizPart>(_ => { });
            await contentManager.CreateAsync(quiz, VersionOptions.Published);

            var definition = LearningSurveyTestSupport.Definition(
                quiz.DisplayText,
                LearningSurveyTestSupport.SingleChoice("moon", "Which planet has Phobos?", ("venus", "Venus"), ("mars", "Mars")));

            definition.Pages[0].Questions[0].Scoring = new SurveyQuestionScoring { Points = 1, CorrectChoiceIds = ["mars"] };
            definition.Scoring.Enabled = true;
            await LearningSurveyTestSupport.PublishAsync(services, LearningSurveyTestSupport.SurveyIdOf(quiz), definition, survey =>
            {
                survey.Access ??= new SurveyAccessSettings();
                survey.Access.Anonymity = AnonymityMode.Anonymous;
            });

            var lesson = await NewItemAsync(contentManager, course, LearningSurveysConstants.ContentTypes.Choice, "Next step", CompletionModes.Submitted);

            lesson.Alter<CourseSurveyPart>(_ => { });
            await contentManager.CreateAsync(lesson, VersionOptions.Published);

            var enrollmentId = await PublishAndEnrollAsync(services, contentManager, course, [quiz.ContentItemId, lesson.ContentItemId]);

            return (CourseId: course.ContentItemId, QuizId: quiz.ContentItemId, EnrollmentId: enrollmentId);
        });
        using var learner = await _fixture.CreateClientAsync("learner1");
        var path = $"learning/courses/{setup.CourseId}/play/{setup.QuizId}";
        var player = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);

        await LearningSurveyTestSupport.AnswerOverHttpAsync(learner, $"learning/quizzes/{setup.QuizId}/start", player, new Dictionary<string, string>
        {
            ["q.moon"] = "mars",
        });

        await _fixture.InTenantAsync(async services =>
        {
            var enrollment = await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(setup.EnrollmentId);
            await services.GetRequiredService<ILearnerProgressService>().ReopenItemAsync(enrollment, setup.QuizId);
        });

        await _fixture.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var enrollment = await store.FindFreshAsync(setup.EnrollmentId);

            enrollment.AccessEndsUtc = DateTime.UtcNow.AddMinutes(-1);
            await store.SaveAsync(enrollment);
            await services.GetRequiredService<global::YesSql.ISession>().SaveChangesAsync();
        });

        // Act: the hourly upkeep ends the learner's access.
        await _fixture.InTenantAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());

        var (status, progress) = await _fixture.InTenantAsync(async services =>
            ((await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(setup.EnrollmentId)).Status,
            (await services.GetRequiredService<ILearnerProgressService>().GetAsync(setup.EnrollmentId))?.Find(setup.QuizId)));

        // Assert
        Assert.Equal(EnrollmentStatus.Expired, status);
        Assert.Equal(CourseItemState.Completed, progress?.State);
    }

    [Fact]
    public async Task R10_ACopiedQuiz_KeepsItsAccessCode()
    {
        // Arrange
        var setup = await CreateQuizCourseAsync(definition => { }, survey => { });

        await _fixture.InTenantAsync(async services =>
        {
            var survey = await services.GetRequiredService<ISurveyManager>().FindByIdAsync(setup.SurveyId);

            await services.GetRequiredService<QuizStartSettings>().SaveAsync(survey, QuizAccessCode, removeAccessCode: false, HonorStatement);
        });

        // Act
        var copySurveyId = await _fixture.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var copy = await contentManager.CloneAsync(await contentManager.GetAsync(setup.QuizId, VersionOptions.Latest));

            return LearningSurveyTestSupport.SurveyIdOf(copy);
        });

        var (copied, collector) = await _fixture.InTenantAsync(async services =>
            (await services.GetRequiredService<ISurveyManager>().FindByIdAsync(copySurveyId),
            await services.GetRequiredService<SurveyCollectorStore>().FindDefaultAsync(copySurveyId)));

        // Assert
        Assert.NotEqual(setup.SurveyId, copySurveyId);
        Assert.Equal(HonorStatement, copied.Access.Statement);
        Assert.NotNull(collector);
        Assert.True(SurveyCollectorManager.VerifyPassword(collector, QuizAccessCode));
        Assert.False(SurveyCollectorManager.VerifyPassword(collector, QuizAccessCode + "x"));
    }

    [Fact]
    public async Task R11_AttemptAgain_OverAnAttemptWhoseTimeRanOut_StartsANewAttempt()
    {
        // Arrange: an attempt whose time ran out while the learner was away, on a quiz with attempts left.
        var setup = await CreateQuizCourseAsync(definition => { }, survey => survey.Access.Limits = new RespondentLimits());
        using var learner = await _fixture.CreateClientAsync("learner1");
        var path = $"learning/courses/{setup.CourseId}/play/{setup.QuizId}";
        var player = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);
        var first = await PostQuizStartAsync(learner, setup.QuizId, player, accessCode: null, acceptStatement: false);

        Assert.Contains("/s/r/", first.Headers.Location?.OriginalString, StringComparison.Ordinal);

        var firstId = await ExpireOpenAttemptAsync(setup.SurveyId, setup.EnrollmentId, DateTime.UtcNow.AddMinutes(-5));
        var expired = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);

        // Act
        var again = await PostAttemptAgainAsync(learner, setup.QuizId, expired);
        var responses = await _fixture.InTenantAsync(services =>
            services.GetRequiredService<ILearningSurveyService>().ListEnrollmentResponsesAsync(setup.SurveyId, setup.EnrollmentId));

        // Assert: the attempt whose time ran out is ended, and the learner lands on a new one.
        Assert.Contains("Attempt Again", expired, StringComparison.Ordinal);
        Assert.Contains("name=\"attemptAgain\"", expired, StringComparison.Ordinal);
        Assert.Equal(2, responses.Count);
        Assert.NotEqual(SurveyResponseStatus.InProgress, responses.Single(response => response.ItemId == firstId).Status);
        var next = responses.Single(response => response.ItemId != firstId);
        Assert.Equal(SurveyResponseStatus.InProgress, next.Status);
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.EndsWith("/s/r/" + next.ItemId, again.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task R11_AnAttemptInsideItsGracePeriod_IsStillContinued()
    {
        // Arrange: the deadline passed a minute ago, but the quiz gives a last page five minutes of grace.
        var setup = await CreateQuizCourseAsync(definition => definition.Timing.GraceSeconds = 300, survey => survey.Access.Limits = new RespondentLimits());
        using var learner = await _fixture.CreateClientAsync("learner1");
        var path = $"learning/courses/{setup.CourseId}/play/{setup.QuizId}";
        var player = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);

        await PostQuizStartAsync(learner, setup.QuizId, player, accessCode: null, acceptStatement: false);
        await ExpireOpenAttemptAsync(setup.SurveyId, setup.EnrollmentId, DateTime.UtcNow.AddMinutes(-1));

        // Act
        var panel = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Continue Your Attempt", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("Attempt Again", panel, StringComparison.Ordinal);
    }

    private Task<string> ExpireOpenAttemptAsync(string surveyId, string enrollmentId, DateTime deadlineUtc)
        => _fixture.InTenantAsync(async services =>
        {
            var responses = services.GetRequiredService<ICatalog<SurveyResponse>>();
            var attempt = (await services.GetRequiredService<ILearningSurveyService>().ListEnrollmentResponsesAsync(surveyId, enrollmentId))
                .Single(response => response.Status == SurveyResponseStatus.InProgress);
            var stored = await responses.FindByIdAsync(attempt.ItemId, TestContext.Current.CancellationToken);

            stored.DeadlineUtc = deadlineUtc;
            await responses.UpdateAsync(stored, TestContext.Current.CancellationToken);

            return attempt.ItemId;
        });
}
