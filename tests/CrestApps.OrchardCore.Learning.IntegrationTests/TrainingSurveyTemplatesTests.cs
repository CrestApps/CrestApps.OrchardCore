using System.Net;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Learning.Surveys;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The survey templates of training: an update never writes over what an administrator edited, the recommendation question
/// is a Net Promoter Score, and the answers to a needs assessment suggest courses. Also the admin pages of the rules that
/// send the follow-ups.
/// </summary>
[Collection(LearningSiteCollection.Name)]
public sealed class TrainingSurveyTemplatesTests
{
    private readonly LearningSiteFixture _fixture;

    public TrainingSurveyTemplatesTests(LearningSiteFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task UpdatingTheTemplates_LeavesWhatAnAdministratorEditedOrDeleted()
    {
        // Arrange: one template was edited, another deleted, and the course feedback template is the one of the first release.
        var (learner, feedback) = await _fixture.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<SurveyTemplateStore>();
            var edited = await store.FindByNameAsync(LearningSurveysConstants.LearnerFollowUpTemplate);
            var first = await store.FindByNameAsync(LearningSurveysConstants.CourseFeedbackTemplate);

            Assert.Null(edited.ModifiedUtc);
            Assert.Null(first.ModifiedUtc);
            Assert.Contains(Questions(first), question => question.Name == "venue");

            edited.Title = "Our own follow-up";
            edited.ModifiedUtc = DateTime.UtcNow;
            await store.UpdateAsync(edited);
            first.Definition.Pages[0].Questions.RemoveAll(question => question.Name is "venue" or "recommend");
            await store.UpdateAsync(first);

            return (edited.ItemId, first.ItemId);
        });

        // Act: twice, as a second run must change nothing either.
        await UpdateAsync();
        await UpdateAsync();

        // Assert
        await _fixture.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<SurveyTemplateStore>();
            var edited = await store.FindByIdAsync(learner);
            var updated = await store.FindByIdAsync(feedback);

            Assert.Equal("Our own follow-up", edited.Title);
            Assert.Equal(["q1", "q2", "q3", "venue", "recommend", "q4"], Questions(updated).Select(question => question.Name));
            Assert.Null(updated.ModifiedUtc);
            Assert.Single(await store.ListOrderedAsync(), template => template.Name == LearningSurveysConstants.CourseFeedbackTemplate);

            edited.Title = "Follow-up for the learner";
            edited.ModifiedUtc = null;
            await store.UpdateAsync(edited);
        });
    }

    [Theory]
    [InlineData(LearningSurveysConstants.CourseFeedbackTemplate)]
    [InlineData(LearningSurveysConstants.LearnerFollowUpTemplate)]
    [InlineData(LearningSurveysConstants.ManagerFollowUpTemplate)]
    public async Task TheRecommendationQuestion_IsANetPromoterScore_WithTheSameNameEverywhere(string template)
    {
        var question = await _fixture.InTenantAsync(async services => Questions(await services.GetRequiredService<SurveyTemplateStore>().FindByNameAsync(template)).Single(item => item.Name == "recommend"));

        Assert.Equal("Nps", question.Settings["Metric"]?.GetValue<string>());
        Assert.Equal(0, question.Settings["Min"]?.GetValue<int>());
        Assert.Equal(10, question.Settings["Max"]?.GetValue<int>());
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(0, false)]
    public async Task ANeedsAssessment_SuggestsTheCoursesOfWhatAPersonNeeds(int points, bool suggested)
    {
        // Arrange: an open needs assessment whose digital skills suggest the forklift course from 4 points on.
        var cancellationToken = TestContext.Current.CancellationToken;
        var title = "Needs " + Guid.NewGuid().ToString("n")[..6];
        var (surveyId, token) = await _fixture.InTenantAsync(async services =>
        {
            var survey = await services.GetRequiredService<ISurveyManager>().CreateSurveyAsync(new SurveyCreateRequest { Title = title, Template = LearningSurveysConstants.NeedsAssessmentTemplate });
            var published = await services.GetRequiredService<ISurveyPublisher>().PublishAsync(survey.ItemId, "First", "admin");

            Assert.True(published.Succeeded, string.Join(", ", published.Messages.Select(message => message.Message)));

            return (survey.ItemId, (await services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId)).First(collector => collector.Kind == SurveyCollectorKinds.WebLink).Token);
        });
        using var admin = await _fixture.CreateClientAsync("admin");
        var settings = await admin.GetStringAsync($"Admin/surveys/{surveyId}/access", cancellationToken);
        var (action, fields) = TestForm.Read(settings, $"{surveyId}");
        var row = fields.Single(field => field.Key.EndsWith(".Category", StringComparison.Ordinal) && field.Value == "digital").Key[..^".Category".Length];
        fields.RemoveAll(field => field.Key == row + ".MinimumPoints" || field.Key == row + ".CourseIds");
        fields.Add(new(row + ".MinimumPoints", "4"));
        fields.Add(new(row + ".CourseIds", _fixture.OtherCourseId));
        var saved = await admin.PostAsync(action, new FormUrlEncodedContent(fields), cancellationToken);

        // Act
        using var learner = await _fixture.CreateClientAsync("learner2");
        var landing = await learner.GetStringAsync($"s/{token}", cancellationToken);
        var started = await learner.PostAsync($"s/{token}/start", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = LearningSiteFixture.Token(landing) }), cancellationToken);
        var path = started.Headers.Location!.OriginalString;
        var definition = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<ISurveyVersionCache>().GetPublishedAsync(await services.GetRequiredService<ISurveyManager>().FindByIdAsync(surveyId))).Definition);

        for (var i = 0; i < definition.Pages.Count; i++)
        {
            var page = await learner.GetStringAsync(path, cancellationToken);
            var form = new MultipartFormDataContent
            {
                { new StringContent(LearningSiteFixture.Token(page)), "__RequestVerificationToken" },
                { new StringContent(LearningSurveyTestSupport.PageId(page)), "pageId" },
                { new StringContent(i == definition.Pages.Count - 1 ? "finish" : "next"), "direction" },
            };

            foreach (var question in definition.Pages[i].Questions.Where(question => question.ControlType == SurveyControlNames.SingleChoice))
            {
                form.Add(new StringContent(question.Choices[definition.Pages[i].Name == "digital" ? points : 0].Id), $"q.{question.Id}");
            }

            var next = await learner.PostAsync(path, form, cancellationToken);
            path = next.Headers.Location!.OriginalString;
        }

        var done = await learner.GetStringAsync(path, cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.EndsWith("/done", path, StringComparison.Ordinal);
        Assert.Equal(suggested, done.Contains("data-suggested-courses", StringComparison.Ordinal));
        Assert.Equal(suggested, done.Contains("Forklift Basics", StringComparison.Ordinal));
        Assert.DoesNotContain("Your score", done, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARule_IsMadeInTheAdmin_Exported_AndImportedAgain()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var admin = await _fixture.CreateClientAsync("admin");
        var name = "After a month " + Guid.NewGuid().ToString("n")[..6];
        var surveyId = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<ISurveyManager>().CreateSurveyAsync(new SurveyCreateRequest { Title = name, Template = LearningSurveysConstants.LearnerFollowUpTemplate })).ItemId);
        var create = await admin.GetStringAsync("Admin/learning/evaluations/create", cancellationToken);
        var fields = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", LearningSiteFixture.Token(create)),
            new("EvaluationRule.SurveyId", surveyId),
            new("EvaluationRule.Enabled", "true"),
            new("EvaluationRule.CourseIds", _fixture.CourseId),
            new("EvaluationRule.Who", nameof(EvaluationRespondent.Manager)),
            new("EvaluationRule.DaysAfterCompletion", "45"),
            new("EvaluationRule.MinimumDaysBetween", "0"),
        };

        // Act
        var refused = await admin.PostAsync("Admin/learning/evaluations/create", new FormUrlEncodedContent(fields), cancellationToken);
        var saved = await admin.PostAsync("Admin/learning/evaluations/create", new FormUrlEncodedContent([.. fields, new("EvaluationRule.DisplayText", name)]), cancellationToken);
        var list = await admin.GetStringAsync("Admin/learning/evaluations", cancellationToken);
        var rule = await FindRuleAsync(name);
        var edit = await admin.GetStringAsync($"Admin/learning/evaluations/edit/{rule.ItemId}", cancellationToken);

        await _fixture.InTenantAsync(services => LearningSiteFixture.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "Rules",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = LearningSurveysConstants.EvaluationRulesStep,
                ["Rules"] = new JsonArray(new JsonObject { ["ItemId"] = rule.ItemId, ["DisplayText"] = name, ["SurveyId"] = surveyId, ["DaysAfterCompletion"] = 60 }),
            }),
        }));
        var imported = await FindRuleAsync(name);
        await _fixture.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<EvaluationRule>>();
            await manager.DeleteAsync(await manager.FindByIdAsync(rule.ItemId));
        });
        using var learner = await _fixture.CreateClientAsync("learner1");
        var forbidden = await learner.GetAsync("Admin/learning/evaluations", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("A name is required.", await refused.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains(name, list, StringComparison.Ordinal);
        Assert.Contains("45 days after", list, StringComparison.Ordinal);
        Assert.Equal((EvaluationRespondent.Manager, 45, 0), (rule.Who, rule.DaysAfterCompletion, rule.MinimumDaysBetween));
        Assert.Equal([_fixture.CourseId], rule.CourseIds);
        Assert.Contains("Workplace Safety", edit, StringComparison.Ordinal);
        Assert.Equal((EvaluationRespondent.Manager, 60), (imported.Who, imported.DaysAfterCompletion));
        Assert.NotEqual(HttpStatusCode.OK, forbidden.StatusCode);
    }

    private Task<EvaluationRule> FindRuleAsync(string name)
        => _fixture.InTenantAsync(async services => (await services.GetRequiredService<ICatalogManager<EvaluationRule>>().GetAllAsync()).Single(rule => rule.DisplayText == name));

    private static IEnumerable<SurveyQuestion> Questions(SurveyTemplate template)
        => template.Definition.Pages.SelectMany(page => page.Questions);

    private Task UpdateAsync()
        => _fixture.InTenantAsync(services =>
        {
            var migration = services.GetServices<IDataMigration>().Single(item => item.GetType().Name == "LearningSurveysMigrations");

            return (Task)migration.GetType().GetMethod("UpdateFrom1Async")!.Invoke(migration, null);
        });
}
