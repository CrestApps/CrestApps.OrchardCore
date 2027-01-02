using System.Net;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.Surveys;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// Evaluation rules ask the learner and the manager about a completed course on the right day, once, and nobody who
/// should no longer be asked; the learner reads the manager's answer only when the rule says so.
/// </summary>
[Collection(LearningSiteCollection.Name)]
public sealed class CourseEvaluationTests : IAsyncLifetime
{
    private readonly LearningSiteFixture _fixture;
    private readonly List<string> _rules = [];
    private TimeSpan _start;

    public CourseEvaluationTests(LearningSiteFixture fixture)
    {
        _fixture = fixture;
    }

    public ValueTask InitializeAsync()
    {
        // Follow-ups go out in working hours only, so each test starts on a Monday at noon.
        var now = DateTime.UtcNow;
        _start = now.Date.AddDays(((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7 + 7).AddHours(12) - now;
        _fixture.Clock.Offset = _start;

        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _fixture.Clock.Offset = TimeSpan.Zero;

        await _fixture.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<EvaluationRule>>();

            foreach (var id in _rules)
            {
                if (await manager.FindByIdAsync(id) is { } rule)
                {
                    await manager.DeleteAsync(rule);
                }
            }
        });
    }

    [Fact]
    public async Task OverFourMonths_TheLearnerAndTheManager_AreAskedOnceOnTheirDays()
    {
        // Arrange
        var people = await CreatePeopleAsync();
        var learnerSurvey = await CreateSurveyAsync(LearningSurveysConstants.LearnerFollowUpTemplate);
        var managerSurvey = await CreateSurveyAsync(LearningSurveysConstants.ManagerFollowUpTemplate);
        await CreateRuleAsync(learnerSurvey, EvaluationRespondent.Learner, 30);
        await CreateRuleAsync(managerSurvey, EvaluationRespondent.Manager, 90);

        // Act
        var enrollmentId = await CompleteAsync(people.LearnerId);
        var asked = new List<(int Day, int Learner, int Manager)>();

        foreach (var day in new[] { 1, 29, 31, 60, 89, 91, 120 })
        {
            await MoveToDayAsync(day);
            asked.Add((day, (await InvitationsAsync(learnerSurvey)).Count, (await InvitationsAsync(managerSurvey)).Count));
        }

        // Assert
        Assert.Equal([(1, 0, 0), (29, 0, 0), (31, 1, 0), (60, 1, 0), (89, 1, 0), (91, 1, 1), (120, 1, 1)], asked);

        var toLearner = Assert.Single(await InvitationsAsync(learnerSurvey));
        var toManager = Assert.Single(await InvitationsAsync(managerSurvey));
        var details = SurveyInvitationDetails.Of(toManager);
        Assert.Equal(people.LearnerId, toLearner.UserId);
        Assert.Equal("Forklift Basics", SurveyInvitationDetails.Of(toLearner).About);
        Assert.Equal(people.ManagerId, toManager.UserId);
        Assert.Contains(people.LearnerName, details.About, StringComparison.Ordinal);
        Assert.Equal("Forklift Basics", details.Variables[LearningSurveysConstants.CourseVariable]);
        Assert.Equal(people.LearnerName, details.Variables[LearningSurveysConstants.LearnerVariable]);
        Assert.Equal(LearningSurveyContexts.Evaluation(enrollmentId), SurveyInvitationService.ContextOf(toManager));
    }

    [Fact]
    public async Task ASecondCourseWithinTheDaysBetween_IsNotAskedAbout_AndALaterOneIs()
    {
        // Arrange
        var people = await CreatePeopleAsync();
        var survey = await CreateSurveyAsync(LearningSurveysConstants.LearnerFollowUpTemplate);
        await CreateRuleAsync(survey, EvaluationRespondent.Learner, 10, between: 30);

        // Act
        await CompleteAsync(people.LearnerId);
        _fixture.Clock.Offset = _start + TimeSpan.FromDays(5);
        await CompleteAsync(people.LearnerId, _fixture.CourseId);
        await MoveToDayAsync(22);
        var afterBoth = (await InvitationsAsync(survey)).Count;
        _fixture.Clock.Offset = _start + TimeSpan.FromDays(40);
        await CompleteAsync(people.LearnerId, await CreateCourseAsync());
        await MoveToDayAsync(53);

        // Assert
        Assert.Equal(1, afterBoth);
        Assert.Equal(2, (await InvitationsAsync(survey)).Count);
    }

    [Fact]
    public async Task AnImportedCompletion_SchedulesNothing()
    {
        // Arrange
        var people = await CreatePeopleAsync();
        var survey = await CreateSurveyAsync(LearningSurveysConstants.LearnerFollowUpTemplate);
        await CreateRuleAsync(survey, EvaluationRespondent.Learner, 1);
        var enrollmentId = Guid.NewGuid().ToString("n")[..26];

        // Act
        await _fixture.InTenantAsync(services => LearningSiteFixture.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "ImportedCompletion",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "LearningEnrollments",
                ["Enrollments"] = new JsonArray(new JsonObject
                {
                    ["ItemId"] = enrollmentId,
                    ["Number"] = "IMPORT-" + enrollmentId[..6],
                    ["UserName"] = people.LearnerName,
                    ["CourseId"] = _fixture.OtherCourseId,
                    ["Status"] = nameof(EnrollmentStatus.Completed),
                    ["CompletedUtc"] = DateTime.UtcNow,
                }),
            }),
        }));
        await MoveToDayAsync(7);

        // Assert
        Assert.Empty(await InvitationsAsync(survey));
        Assert.Equal(EnrollmentStatus.Completed, (await _fixture.InTenantAsync(async services => await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollmentId)))?.Status);
        Assert.Empty(await _fixture.InTenantAsync(services => services.GetRequiredService<IFollowUpService>().ListBySubjectAsync(LearningSurveyContexts.Enrollment(enrollmentId))));
    }

    [Theory]
    [InlineData("withdrawn", EvaluationRespondent.Learner)]
    [InlineData("account off", EvaluationRespondent.Learner)]
    [InlineData("no manager", EvaluationRespondent.Manager)]
    [InlineData("manager left", EvaluationRespondent.Manager)]
    [InlineData("rule off", EvaluationRespondent.Learner)]
    [InlineData("survey closed", EvaluationRespondent.Learner)]
    public async Task SomeoneWhoShouldNoLongerBeAsked_GetsNothing(string what, EvaluationRespondent who)
    {
        // Arrange
        var people = await CreatePeopleAsync();
        var survey = await CreateSurveyAsync(who == EvaluationRespondent.Manager ? LearningSurveysConstants.ManagerFollowUpTemplate : LearningSurveysConstants.LearnerFollowUpTemplate);
        var ruleId = await CreateRuleAsync(survey, who, 30);
        await CompleteAsync(people.LearnerId, withdraw: what == "withdrawn");

        // Act
        await _fixture.InTenantAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();

            switch (what)
            {
                case "account off":
                    var users = services.GetRequiredService<UserManager<IUser>>();
                    var user = (User)await users.FindByIdAsync(people.LearnerId);
                    user.IsEnabled = false;
                    await users.UpdateAsync(user);
                    break;
                case "no manager":
                    var learner = await staff.FindByUserIdAsync(people.LearnerId);
                    learner.ManagerId = null;
                    await staff.UpdateAsync(learner);
                    break;
                case "manager left":
                    var manager = await staff.FindByUserIdAsync(people.ManagerId);
                    manager.Status = StaffStatus.Terminated;
                    await staff.UpdateAsync(manager);
                    break;
                case "rule off":
                    var rules = services.GetRequiredService<ICatalogManager<EvaluationRule>>();
                    var rule = await rules.FindByIdAsync(ruleId);
                    rule.Enabled = false;
                    await rules.UpdateAsync(rule);
                    break;
                case "survey closed":
                    var surveys = services.GetRequiredService<ISurveyManager>();
                    var closed = await surveys.FindByIdAsync(survey);
                    closed.Status = SurveyStatus.Closed;
                    await surveys.UpdateAsync(closed);
                    break;
            }
        });
        await MoveToDayAsync(31);

        // Assert
        Assert.Empty(await InvitationsAsync(survey));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatTheManagerAnswered_IsShownToTheLearner_OnlyWhenTheRuleSharesIt(bool shared)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var people = await CreatePeopleAsync();
        var survey = await CreateSurveyAsync(LearningSurveysConstants.ManagerFollowUpTemplate);
        await CreateRuleAsync(survey, EvaluationRespondent.Manager, 7, shared: shared);
        var enrollmentId = await CompleteAsync(people.LearnerId, _fixture.CourseId);
        await MoveToDayAsync(8);
        using var manager = await _fixture.CreateClientAsync(people.ManagerName);
        using var learner = await _fixture.CreateClientAsync(people.LearnerName);
        using var other = await _fixture.CreateClientAsync("learner1");

        // Act
        var (html, responseId) = await AnswerInvitationAsync(manager, people.ManagerId, survey, "Help with reversing.");
        var ofLearner = await learner.GetAsync($"s/r/{responseId}/answers", cancellationToken);
        var ofOther = await other.GetAsync($"s/r/{responseId}/answers", cancellationToken);
        var panel = await ReadAsync(learner, $"learning/courses/{_fixture.CourseId}/completed", cancellationToken);
        using var admin = await _fixture.CreateClientAsync("admin");
        var enrollmentPage = await ReadAsync(admin, $"Admin/learning/enrollments/{enrollmentId}", cancellationToken);

        // Assert
        Assert.Contains("Training evaluation", enrollmentPage, StringComparison.Ordinal);
        Assert.Contains($"Invited to a survey: {people.ManagerName}.", enrollmentPage, StringComparison.Ordinal);
        Assert.Contains("Workplace Safety", html, StringComparison.Ordinal);
        Assert.Contains(shared ? $"{people.LearnerName} can read your answers." : $"{people.LearnerName} does not see your answers.", html, StringComparison.Ordinal);
        Assert.Equal(shared ? HttpStatusCode.OK : HttpStatusCode.NotFound, ofLearner.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ofOther.StatusCode);
        Assert.Equal(shared, panel.Contains("What your manager answered", StringComparison.Ordinal));

        if (shared)
        {
            Assert.Contains("Help with reversing.", await ofLearner.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);
        }
    }

    private async Task<(string Html, string ResponseId)> AnswerInvitationAsync(HttpClient client, string userId, string surveyId, string answer)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var notices = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<INotificationManager>().ListAsync(new NotificationFilter { UserId = userId })).ToList());
        var url = Assert.Single(notices, notice => notice.Url?.Contains("/s/i/", StringComparison.Ordinal) == true).Url;
        var link = url[url.IndexOf("s/i/", StringComparison.Ordinal)..];
        var landing = await ReadAsync(client, link, cancellationToken);
        var started = await client.PostAsync(link, new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = LearningSiteFixture.Token(landing) }), cancellationToken);
        var path = started.Headers.Location?.OriginalString;

        Assert.Contains("/s/r/", path, StringComparison.Ordinal);

        var html = WebUtility.HtmlDecode(await ReadAsync(client, path, cancellationToken));
        var definition = await _fixture.InTenantAsync(async services =>
        {
            var survey = await services.GetRequiredService<ISurveyManager>().FindByIdAsync(surveyId);

            return (await services.GetRequiredService<ISurveyVersionCache>().GetPublishedAsync(survey)).Definition;
        });
        var questions = definition.Pages.SelectMany(page => page.Questions).ToDictionary(question => question.Name);
        var submitted = await client.PostAsync(path.Split('?')[0], new MultipartFormDataContent
        {
            { new StringContent(LearningSiteFixture.Token(html)), "__RequestVerificationToken" },
            { new StringContent(LearningSurveyTestSupport.PageId(html)), "pageId" },
            { new StringContent("finish"), "direction" },
            { new StringContent(questions["used"].Choices[0].Id), $"q.{questions["used"].Id}" },
            { new StringContent(answer), $"q.{questions["support"].Id}" },
            { new StringContent("9"), $"q.{questions["recommend"].Id}" },
        }, cancellationToken);

        Assert.EndsWith("/done", submitted.Headers.Location?.OriginalString, StringComparison.Ordinal);

        var invitation = Assert.Single(await InvitationsAsync(surveyId));

        return (html, invitation.ResponseId);
    }

    private static async Task<string> ReadAsync(HttpClient client, string path, CancellationToken cancellationToken)
    {
        var response = await client.GetAsync(path, cancellationToken);

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {response.StatusCode} {response.Headers.Location}");

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private async Task MoveToDayAsync(int day)
    {
        _fixture.Clock.Offset = _start + TimeSpan.FromDays(day);
        await _fixture.InTenantAsync(services => services.GetRequiredService<FollowUpProcessor>().RunDueAsync());
    }

    private Task<IReadOnlyList<SurveyInvitation>> InvitationsAsync(string surveyId)
        => _fixture.InTenantAsync(services => services.GetRequiredService<SurveyInvitationStore>().ListBySurveyAsync(surveyId));

    private Task<string> CreateSurveyAsync(string template)
        => _fixture.InTenantAsync(async services =>
        {
            var survey = await services.GetRequiredService<ISurveyManager>().CreateSurveyAsync(new SurveyCreateRequest { Title = "Evaluation " + Guid.NewGuid().ToString("n")[..6], Template = template });
            var published = await services.GetRequiredService<ISurveyPublisher>().PublishAsync(survey.ItemId, "First", "admin");

            Assert.True(published.Succeeded, string.Join(", ", published.Messages.Select(message => message.Message)));

            return survey.ItemId;
        });

    private async Task<string> CreateRuleAsync(string surveyId, EvaluationRespondent who, int days, int between = 0, bool shared = false)
    {
        var id = await _fixture.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<EvaluationRule>>();
            var rule = await manager.NewAsync();
            rule.DisplayText = $"After {days} days";
            rule.SurveyId = surveyId;
            rule.Who = who;
            rule.DaysAfterCompletion = days;
            rule.MinimumDaysBetween = between;
            rule.ShareWithLearner = shared;
            Assert.True((await manager.ValidateAsync(rule)).Succeeded);
            await manager.CreateAsync(rule);

            return rule.ItemId;
        });

        _rules.Add(id);

        return id;
    }

    private Task<string> CompleteAsync(string userId, string courseId = null, bool withdraw = false)
        => _fixture.InTenantAsync(async services =>
        {
            var enrollments = services.GetRequiredService<IEnrollmentService>();
            var enrolled = await enrollments.EnrollAsync(new EnrollmentRequest
            {
                UserId = userId,
                CourseId = courseId ?? _fixture.OtherCourseId,
                Source = LearningConstants.EnrollmentSources.Manual,
                SourceId = Guid.NewGuid().ToString("n"),
            });

            Assert.True(enrolled.Succeeded, enrolled.ErrorCode);

            var completed = await enrollments.ChangeStatusAsync(enrolled.Enrollment.ItemId, withdraw ? EnrollmentStatus.Withdrawn : EnrollmentStatus.Completed, "admin", "Passed in class.");

            Assert.True(completed.Succeeded, completed.ErrorCode);

            return enrolled.Enrollment.ItemId;
        });

    private Task<string> CreateCourseAsync()
        => _fixture.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = await contentManager.NewAsync(LearningConstants.ContentTypes.Course);
            course.DisplayText = "Later course " + Guid.NewGuid().ToString("n")[..6];
            await contentManager.CreateAsync(course, VersionOptions.Published);

            return course.ContentItemId;
        });

    private Task<(string LearnerId, string LearnerName, string ManagerId, string ManagerName)> CreatePeopleAsync()
        => _fixture.InTenantAsync(async services =>
        {
            var suffix = Guid.NewGuid().ToString("n")[..6];
            var learnerId = await LearningSiteFixture.CreateUserAsync(services, "evaluated" + suffix);
            var managerId = await LearningSiteFixture.CreateUserAsync(services, "manager" + suffix);
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var manager = await staff.NewAsync();
            manager.DisplayName = "Manager " + suffix;
            manager.UserId = managerId;
            await staff.CreateAsync(manager);
            var learner = await staff.NewAsync();
            learner.DisplayName = "Learner " + suffix;
            learner.UserId = learnerId;
            learner.ManagerId = manager.ItemId;
            await staff.CreateAsync(learner);

            return (learnerId, "evaluated" + suffix, managerId, "manager" + suffix);
        });
}
