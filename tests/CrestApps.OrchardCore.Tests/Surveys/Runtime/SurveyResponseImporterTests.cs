using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.Runtime;

public sealed class SurveyResponseImporterTests
{
    private static readonly DateTime _started = new(2025, 3, 4, 22, 15, 0, DateTimeKind.Utc);
    private static readonly RecordRef _enrollment = new("LearningEnrollment", "enrollment1");

    [Fact]
    public async Task ImportAsync_KeepsWhatItWas_AndCountsTowardTheAttempts()
    {
        // Arrange
        await using var site = await IntegrationsTestHarness.CreateAsync();
        var survey = await AddSurveyAsync(site, AnonymityMode.Identified);

        // Act
        var first = await ImportAsync(site, survey, Attempt("learner1"));
        var second = await ImportAsync(site, survey, Attempt("learner1"));

        // Assert
        Assert.True(first.Created);
        Assert.Equal((8m, 10m, 80m), (first.Response.Score, first.Response.MaxScore, first.Response.Percent));
        Assert.Equal(_started, first.Response.StartedUtc);
        Assert.Equal("Paris", Assert.Single(first.Response.Transcript).Answer);
        Assert.NotNull(first.Response.ImportedUtc);
        Assert.Equal("learner1", first.Response.Respondent?.Id);
        Assert.NotEqual(first.Response.Number, second.Response.Number);

        var counts = await site.RunAsync(services => services.GetRequiredService<SurveyParticipationService>().CountAsync(survey, SurveyRespondentKeys.For(survey, null, new SurveyRespondentIdentity { UserId = "learner1" }, null), _enrollment, _started.AddYears(1)));
        Assert.Equal(2, counts.Completed.Total);
    }

    [Fact]
    public async Task ImportAsync_TheSameResponseAgain_ReplacesIt_AndCountsOnce()
    {
        // Arrange
        await using var site = await IntegrationsTestHarness.CreateAsync();
        var survey = await AddSurveyAsync(site, AnonymityMode.Identified);
        var first = await ImportAsync(site, survey, Attempt("learner1"));
        var changed = Attempt("learner1");
        changed.ItemId = first.Response.ItemId;
        changed.Score = 9m;

        // Act
        var again = await ImportAsync(site, survey, changed);

        // Assert
        Assert.False(again.Created);
        var stored = Assert.Single(await site.RunAsync(async services => await services.GetRequiredService<SurveyResponseStore>().GetAllAsync()));
        Assert.Equal(9m, stored.Score);
        Assert.Equal(first.Response.Number, stored.Number);

        var counts = await site.RunAsync(services => services.GetRequiredService<SurveyParticipationService>().CountAsync(survey, SurveyRespondentKeys.For(survey, null, new SurveyRespondentIdentity { UserId = "learner1" }, null), _enrollment, _started.AddYears(1)));
        Assert.Equal(1, counts.Completed.Total);
    }

    [Fact]
    public async Task ImportAsync_AnAttemptThatWasNotFinished_IsAbandoned()
    {
        // Arrange
        await using var site = await IntegrationsTestHarness.CreateAsync();
        var survey = await AddSurveyAsync(site, AnonymityMode.Identified);
        var attempt = Attempt("learner1");
        attempt.Status = SurveyResponseStatus.InProgress;
        attempt.CompletedUtc = null;
        attempt.DeadlineUtc = _started.AddHours(1);

        // Act
        var result = await ImportAsync(site, survey, attempt);

        // Assert
        Assert.Equal(SurveyResponseStatus.Abandoned, result.Response.Status);
        Assert.Null(result.Response.DeadlineUtc);
    }

    [Fact]
    public async Task ImportAsync_ForAnAnonymousSurvey_KeepsNobody_AndOnlyTheDay()
    {
        // Arrange
        await using var site = await IntegrationsTestHarness.CreateAsync();
        var survey = await AddSurveyAsync(site, AnonymityMode.Anonymous);

        // Act
        var result = await ImportAsync(site, survey, Attempt("learner1"));

        // Assert
        var response = result.Response;
        Assert.Null(response.UserId);
        Assert.Null(response.Respondent);
        Assert.Null(response.Number);
        Assert.NotEqual(_enrollment, response.Context);
        Assert.Equal(new DateTime(2025, 3, 4, 12, 0, 0, DateTimeKind.Utc), response.StartedUtc);
        Assert.Equal(response.StartedUtc, response.CompletedUtc);
        Assert.Empty(await site.RunAsync(async services => await services.GetRequiredService<SurveyParticipationStore>().GetAllAsync()));
    }

    private static SurveyResponse Attempt(string userId)
        => new()
        {
            SurveyVersionId = "version1",
            VersionNumber = 1,
            UserId = userId,
            Context = _enrollment,
            AttemptNumber = 1,
            Status = SurveyResponseStatus.Completed,
            Grading = GradingStatus.Graded,
            StartedUtc = _started,
            CompletedUtc = _started.AddMinutes(20),
            Score = 8m,
            MaxScore = 10m,
            Percent = 80m,
            ImportedFrom = "Moodle",
            Transcript = [new SurveyTranscriptEntry { Question = "What is the capital of France?", Answer = "Paris", RightAnswer = "Paris", Points = 1m, MaxPoints = 1m }],
        };

    private static async Task<Survey> AddSurveyAsync(IntegrationsTestHarness site, AnonymityMode anonymity)
    {
        var survey = IntegrationsTestHarness.NewSurvey("survey1", "quiz", anonymity);

        await site.RunAsync(async services => await services.GetRequiredService<SurveyStore>().CreateAsync(survey));

        return survey;
    }

    private static Task<SurveyResponseImportResult> ImportAsync(IntegrationsTestHarness site, Survey survey, SurveyResponse response)
        => site.RunAsync(services => services.GetRequiredService<ISurveyResponseImporter>().ImportAsync(new SurveyResponseImport { Survey = survey, Response = response, CountsTowardLimits = true }));
}
