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
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// Review 13, round 2: a timed attempt started while the learner had access and submitted at its deadline after access
/// ended reaches the gradebook (finding 2), also when it is anonymous and the upkeep had already expired the enrollment
/// (finding 3); and only "Attempt Again" starts a new attempt over one whose time ran out, while "Continue Your Attempt"
/// and a refused new attempt land on the ended attempt (finding 4).
/// </summary>
public sealed partial class QuizPanelRulesTests
{
    [Fact]
    public async Task R13F2_ATimedAttemptSubmittedAtItsDeadlineAfterAccessEnded_ReachesTheGradebook()
    {
        // Arrange: the learner started an hour ago, their access ended 30 minutes ago, and the attempt's time ran out
        // five minutes ago; the hourly upkeep has expired the enrollment.
        var setup = await CreateQuizCourseAsync(definition => { }, survey => survey.Access.Limits = new RespondentLimits());
        using var learner = await _fixture.CreateClientAsync("learner1");
        var path = $"learning/courses/{setup.CourseId}/play/{setup.QuizId}";
        var player = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);
        var responseId = ResponseIdOf(await PostQuizStartAsync(learner, setup.QuizId, player, accessCode: null, acceptStatement: false));

        await BackdateAttemptAsync(responseId, startedUtc: DateTime.UtcNow.AddHours(-1), deadlineUtc: DateTime.UtcNow.AddMinutes(-5));
        await EndAccessAsync(setup.EnrollmentId, DateTime.UtcNow.AddMinutes(-30));
        await _fixture.InTenantAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());

        // Act: the deadline task submits the attempt, with no learner request.
        await _fixture.InTenantAsync(services => services.GetRequiredService<ISurveyResponseService>().SubmitAtDeadlineAsync(responseId));

        var (response, progress) = await _fixture.InTenantAsync(async services =>
            (await services.GetRequiredService<ICatalog<SurveyResponse>>().FindByIdAsync(responseId, TestContext.Current.CancellationToken),
            (await services.GetRequiredService<ILearnerProgressService>().GetAsync(setup.EnrollmentId))?.Find(setup.QuizId)));

        // Assert
        Assert.Equal(SurveyResponseStatus.Completed, response.Status);
        Assert.NotNull(progress?.Score);
        Assert.Equal(1, progress.Attempts);
    }

    [Fact]
    public async Task R13F3_AnAnonymousAttemptSubmittedAfterTheEnrollmentExpired_IsRecordedByTheNextUpkeep()
    {
        // Arrange: an anonymous timed attempt started while the learner had access; the upkeep expired the enrollment
        // before the deadline task submitted the attempt.
        var setup = await _fixture.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = await NewCourseAsync(contentManager, "Anonymous quiz after expiry");
            var quiz = await NewItemAsync(contentManager, course, AssessmentsConstants.ContentTypes.Quiz, "Rings quiz", CompletionModes.Submitted);

            quiz.Alter<QuizPart>(_ => { });
            await contentManager.CreateAsync(quiz, VersionOptions.Published);

            var definition = LearningSurveyTestSupport.Definition(
                quiz.DisplayText,
                LearningSurveyTestSupport.SingleChoice("rings", "Which planet has bright rings?", ("saturn", "Saturn"), ("mars", "Mars")));

            definition.Pages[0].Questions[0].Scoring = new SurveyQuestionScoring { Points = 1, CorrectChoiceIds = ["saturn"] };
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
        var responseId = ResponseIdOf(await PostQuizStartAsync(learner, setup.QuizId, player, accessCode: null, acceptStatement: false));

        await BackdateAttemptAsync(responseId, startedUtc: DateTime.UtcNow.AddHours(-1), deadlineUtc: DateTime.UtcNow.AddMinutes(-5));
        await EndAccessAsync(setup.EnrollmentId, DateTime.UtcNow.AddMinutes(-30));
        await _fixture.InTenantAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());
        await _fixture.InTenantAsync(services => services.GetRequiredService<ISurveyResponseService>().SubmitAtDeadlineAsync(responseId));

        // Act: the next hourly upkeep.
        await _fixture.InTenantAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());

        var (status, progress) = await _fixture.InTenantAsync(async services =>
            ((await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(setup.EnrollmentId)).Status,
            (await services.GetRequiredService<ILearnerProgressService>().GetAsync(setup.EnrollmentId))?.Find(setup.QuizId)));

        // Assert
        Assert.Equal(EnrollmentStatus.Expired, status);
        Assert.Equal(CourseItemState.Completed, progress?.State);
    }

    [Fact]
    public async Task R13F4_ContinueYourAttempt_AfterItsTimeRanOut_EndsItAndStartsNoOther()
    {
        // Arrange: the panel offered Continue while time was left; the learner presses it after the deadline and grace.
        var setup = await CreateQuizCourseAsync(definition => { }, survey => survey.Access.Limits = new RespondentLimits());
        using var learner = await _fixture.CreateClientAsync("learner1");
        var path = $"learning/courses/{setup.CourseId}/play/{setup.QuizId}";
        var player = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);
        var firstId = ResponseIdOf(await PostQuizStartAsync(learner, setup.QuizId, player, accessCode: null, acceptStatement: false));
        var open = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);

        await ExpireOpenAttemptAsync(setup.SurveyId, setup.EnrollmentId, DateTime.UtcNow.AddMinutes(-5));

        // Act: the Continue form, which posts no "attempt again".
        var continued = await PostQuizStartAsync(learner, setup.QuizId, open, accessCode: null, acceptStatement: false);
        var responses = await _fixture.InTenantAsync(services =>
            services.GetRequiredService<ILearningSurveyService>().ListEnrollmentResponsesAsync(setup.SurveyId, setup.EnrollmentId));

        // Assert: the learner lands on the ended attempt, and no new attempt is used up.
        Assert.Contains("Continue Your Attempt", open, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"attemptAgain\"", open, StringComparison.Ordinal);
        var only = Assert.Single(responses);
        Assert.Equal(firstId, only.ItemId);
        Assert.NotEqual(SurveyResponseStatus.InProgress, only.Status);
        Assert.EndsWith("/s/r/" + firstId, continued.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task R13F4_AttemptAgain_WithNoAttemptLeft_LandsOnTheEndedAttempt()
    {
        // Arrange: one attempt allowed; its time ran out while the learner was away.
        var setup = await CreateQuizCourseAsync(definition => { }, survey => survey.Access.Limits = new RespondentLimits { Total = 1, Counts = LimitCount.Completed });
        using var learner = await _fixture.CreateClientAsync("learner1");
        var path = $"learning/courses/{setup.CourseId}/play/{setup.QuizId}";
        var player = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);
        var firstId = ResponseIdOf(await PostQuizStartAsync(learner, setup.QuizId, player, accessCode: null, acceptStatement: false));

        await ExpireOpenAttemptAsync(setup.SurveyId, setup.EnrollmentId, DateTime.UtcNow.AddMinutes(-5));
        var expired = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);

        // Act
        var again = await PostAttemptAgainAsync(learner, setup.QuizId, expired);
        var responses = await _fixture.InTenantAsync(services =>
            services.GetRequiredService<ILearningSurveyService>().ListEnrollmentResponsesAsync(setup.SurveyId, setup.EnrollmentId));

        // Assert: the ended attempt shows its ending instead of "You have no attempts left."
        Assert.Contains("name=\"attemptAgain\"", expired, StringComparison.Ordinal);
        var only = Assert.Single(responses);
        Assert.NotEqual(SurveyResponseStatus.InProgress, only.Status);
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.EndsWith("/s/r/" + firstId, again.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task R13F4_AttemptAgain_WithNoAttemptLeftAndAWrongAccessCode_LandsOnTheEndedAttempt()
    {
        // Arrange: one attempt allowed on a quiz with an access code; its time ran out while the learner was away.
        var setup = await CreateQuizCourseAsync(definition => { }, survey => survey.Access.Limits = new RespondentLimits { Total = 1, Counts = LimitCount.Completed });

        await _fixture.InTenantAsync(async services =>
        {
            var survey = await services.GetRequiredService<ISurveyManager>().FindByIdAsync(setup.SurveyId);

            await services.GetRequiredService<QuizStartSettings>().SaveAsync(survey, QuizAccessCode, removeAccessCode: false, statement: null);
        });

        using var learner = await _fixture.CreateClientAsync("learner1");
        var path = $"learning/courses/{setup.CourseId}/play/{setup.QuizId}";
        var player = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);
        var firstId = ResponseIdOf(await PostQuizStartAsync(learner, setup.QuizId, player, QuizAccessCode, acceptStatement: false));

        await ExpireOpenAttemptAsync(setup.SurveyId, setup.EnrollmentId, DateTime.UtcNow.AddMinutes(-5));
        var expired = await learner.GetStringAsync(path, TestContext.Current.CancellationToken);

        // Act: Attempt Again with a mistyped code. No attempt could start, whatever the code.
        var again = await learner.PostAsync($"learning/quizzes/{setup.QuizId}/start", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = LearningSiteFixture.Token(expired),
            ["accessCode"] = QuizAccessCode + "x",
            ["attemptAgain"] = "true",
        }), TestContext.Current.CancellationToken);

        // Assert: the ended attempt shows its ending, rather than a wrong-code error the learner can never get past.
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.EndsWith("/s/r/" + firstId, again.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> PostAttemptAgainAsync(HttpClient client, string quizId, string panel)
        => client.PostAsync($"learning/quizzes/{quizId}/start", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = LearningSiteFixture.Token(panel),
            ["attemptAgain"] = "true",
        }), TestContext.Current.CancellationToken);

    private static string ResponseIdOf(HttpResponseMessage started)
    {
        var location = started.Headers.Location?.OriginalString ?? string.Empty;
        var at = location.IndexOf("/s/r/", StringComparison.Ordinal);

        Assert.True(at >= 0, "The start did not open an attempt: " + location);

        return Uri.UnescapeDataString(location[(at + "/s/r/".Length)..]);
    }

    private Task BackdateAttemptAsync(string responseId, DateTime startedUtc, DateTime deadlineUtc)
        => _fixture.InTenantAsync(async services =>
        {
            var responses = services.GetRequiredService<ICatalog<SurveyResponse>>();
            var stored = await responses.FindByIdAsync(responseId, TestContext.Current.CancellationToken);

            stored.StartedUtc = startedUtc;
            stored.DeadlineUtc = deadlineUtc;
            await responses.UpdateAsync(stored, TestContext.Current.CancellationToken);
        });

    private Task EndAccessAsync(string enrollmentId, DateTime accessEndsUtc)
        => _fixture.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var enrollment = await store.FindFreshAsync(enrollmentId);

            enrollment.AccessEndsUtc = accessEndsUtc;
            await store.SaveAsync(enrollment);
            await services.GetRequiredService<global::YesSql.ISession>().SaveChangesAsync();
        });
}
