using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The quiz attempts and the answers to surveys of a Moodle site moved to a running site.
/// </summary>
public sealed class MoodleAttemptMoveTests
{
    private static readonly string[] _kinds = [MoodleTables.QuizAttempts, MoodleTables.FeedbackCompletions, MoodleTables.ChoiceAnswers];

    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task EveryAttemptAndAnswerOfTheLab_IsKept(string version)
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-attempts");
        var source = await site.AddSourceAsync(version, "FORK-1");
        using var expected = JsonDocument.Parse(await File.ReadAllTextAsync(MoodleLabBackups.ExpectedPath, TestContext.Current.CancellationToken));

        // Act
        var predicted = await site.MoveAsync(source, isDryRun: true, answerWith: AnswerWith);
        var moved = await site.MoveAsync(source);
        var again = await site.MoveAsync(source);

        // Assert
        var responses = await GetResponsesAsync(site);
        Assert.Equal(
            expected.RootElement.GetProperty("quizAttempts").EnumerateArray().Select(DescribeAttempt).Order(StringComparer.Ordinal),
            responses.Where(response => response.Survey == "Forklift quiz").Select(DescribeAttempt).Order(StringComparer.Ordinal));
        Assert.Equal(
            expected.RootElement.GetProperty("surveyAnswers").EnumerateArray().Select(DescribeReply).Order(StringComparer.Ordinal),
            responses.Where(response => response.Survey.EndsWith("feedback", StringComparison.Ordinal)).Select(DescribeReply).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["ada: Monday 2025-01-23", "bruno: Friday 2025-01-23", "dora: Friday 2025-01-23"],
            responses.Where(response => response.Survey == "Pick a training day").Select(response => $"{response.Person}: {ReadChoice(response)} {Day(response.Response)}").Order(StringComparer.Ordinal));

        Assert.Equal(MoodleMoveSite.Describe(predicted, _kinds), MoodleMoveSite.Describe(moved, _kinds));
        Assert.All(again.Where(entry => _kinds.Contains(entry.SourceKind)), entry => Assert.Equal(ImportOutcome.Unchanged, entry.Outcome));
        Assert.Equal(responses.Count, (await GetResponsesAsync(site)).Count);
    }

    [Fact]
    public async Task AnonymousAnswers_AreTiedToNobody()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-anonymous");
        var source = await site.AddSourceAsync("5.3", "FORK-1");

        // Act
        var moved = await site.MoveAsync(source, answerWith: AnswerWith);

        // Assert: not the response, not its place among others, not its time, and not the ledger.
        var responses = (await GetResponsesAsync(site)).Where(response => response.Survey == "Anonymous feedback").Select(response => response.Response).ToList();
        Assert.Equal(2, responses.Count);
        Assert.All(responses, response =>
        {
            Assert.Null(response.UserId);
            Assert.Null(response.Respondent);
            Assert.Null(response.Number);
            Assert.Equal("anonymous", response.Context?.Id);
            Assert.Equal(12, response.CompletedUtc?.Hour);
        });
        Assert.Single(responses.Select(response => response.CompletedUtc).Distinct());

        var entries = moved.Where(entry => entry.SourceKind == MoodleTables.FeedbackCompletions && entry.Reason?.Code == MoodleReasons.Anonymous).ToList();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.StartsWith("anonymous:", entry.SourceId, StringComparison.Ordinal);
            Assert.Equal("Survey", entry.Target.Kind);
            Assert.Null(entry.PersonId);
            Assert.DoesNotContain(responses, response => response.ItemId == entry.Target.Id);
        });
    }

    [Fact]
    public async Task AnAttemptAtTheQuestionsThatAreHere_KeepsItsAnswers_AndTheQuizGoesOn()
    {
        // Arrange: in the lab, the first question was edited after the attempts. Here they answered the one that is still asked.
        await using var site = await MoodleMoveSite.StartAsync("moodle-answers");
        var source = await site.AddSourceAsync(("FORK-1", await MoodleLabBackups.ChangeAsync("5.3", "FORK-1", "activities/quiz_2/quiz.xml", text => text.Replace("<questionid>1</questionid>", "<questionid>7</questionid>", StringComparison.Ordinal))));

        // Act
        var moved = await site.MoveAsync(source, answerWith: AnswerWith);
        var compared = await site.CompareAsync(source);

        // Assert: both of Bruno's have points for "toad", which the question doesn't give here.
        Assert.Equal(
            ["quiz_attempts 1: Created", "quiz_attempts 2: Created AnswersAsText", "quiz_attempts 3: Created AnswersAsText", "quiz_attempts 4: Created NotFinished", "quiz_attempts 5: Created"],
            MoodleMoveSite.Describe(moved, MoodleTables.QuizAttempts));
        Assert.All(compared.Where(entry => entry.SourceKind is MoodleTables.QuizAttempts or MoodleTables.QuizGrades), entry => Assert.Equal(ImportOutcome.Unchanged, entry.Outcome));

        var attempts = (await GetResponsesAsync(site)).Where(response => response.Survey == "Forklift quiz").ToList();
        var ada = attempts.Single(response => response.Person == "ada").Response;
        Assert.Empty(ada.Transcript ?? []);
        Assert.Equal(6, ada.Answers.Count);
        Assert.Equal(7m, ada.Score);

        // Ada can open the attempt like any other, and the quiz is published, so the next one can begin.
        var survey = await site.RunAsync(async services => await services.GetRequiredService<ISession>().Query<Survey, SurveyIndex>(index => index.ItemId == ada.SurveyId, collection: SurveysConstants.CollectionName).FirstOrDefaultAsync(TestContext.Current.CancellationToken));
        Assert.Equal(survey.PublishedVersionId, ada.SurveyVersionId);
    }

    private static string AnswerWith(string key)
        => key.StartsWith("activity:", StringComparison.Ordinal) ? "leave" : "merge";

    private static string DescribeAttempt(JsonElement attempt)
    {
        var isFinished = attempt.GetProperty("state").GetString() == "finished";
        var questions = attempt.GetProperty("questions").EnumerateArray().Select(question => $"{Sort(question.GetProperty("responsesummary").GetString())} {question.GetProperty("mark").GetString()}");

        return $"{attempt.GetProperty("person").GetString()} {attempt.GetProperty("attempt").GetString()} {(isFinished ? "Completed" : "Abandoned")} {attempt.GetProperty("sumgrades").GetString()} {attempt.GetProperty("timestart").GetString()} {(isFinished ? attempt.GetProperty("timefinish").GetString() : null)}: {(isFinished ? string.Join('|', questions) : null)}";
    }

    private static string DescribeAttempt(FoundResponse found)
    {
        var response = found.Response;
        var isFinished = response.Status == SurveyResponseStatus.Completed;

        return $"{found.Person} {response.AttemptNumber} {response.Status} {Format(response.Score)} {Format(response.StartedUtc)} {(isFinished ? Format(response.CompletedUtc) : null)}: {(isFinished ? string.Join('|', response.Transcript.Select(entry => $"{Sort(entry.Answer)} {Format(entry.Points)}")) : null)}";
    }

    // Moodle shuffles the pairs of a matching question for each attempt, so their order differs between the versions of the lab.
    private static string Sort(string answer)
        => answer?.Contains(" -> ", StringComparison.Ordinal) == true ? string.Join("; ", answer.Split("; ").Order(StringComparer.Ordinal)) : answer;

    private static string DescribeReply(JsonElement reply)
        => $"{reply.GetProperty("form").GetString()} {reply.GetProperty("person").GetString()}: {string.Join('|', reply.GetProperty("answers").EnumerateArray().Select(answer => answer.GetProperty("value").GetString()))}";

    private static string DescribeReply(FoundResponse found)
    {
        var answers = found.Response.Answers.OrderBy(answer => answer.Key, StringComparer.Ordinal).Select(answer => answer.Value).ToList();

        return $"{found.Survey} {found.Person}: {answers[0].Values[0]["moodle-q1-c".Length..]}|{Format(answers[1].Number)}|{answers[2].Values[0]}";
    }

    private static string ReadChoice(FoundResponse found)
        => found.Response.Answers["moodle-q1"].Values[0] switch
        {
            "moodle-q1-c1" => "Monday",
            "moodle-q1-c3" => "Friday",
            var other => other,
        };

    private static string Day(SurveyResponse response)
        => response.CompletedUtc?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Format(DateTime? value)
        => value?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string Format(decimal? value)
        => value?.ToString("0.#####", CultureInfo.InvariantCulture);

    private static Task<List<FoundResponse>> GetResponsesAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var surveys = (await session.Query<Survey, SurveyIndex>(collection: SurveysConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken)).ToDictionary(survey => survey.ItemId, survey => survey.Title ?? survey.Draft.Title);
            var users = (await session.Query<User, UserIndex>().ListAsync(TestContext.Current.CancellationToken)).ToDictionary(user => user.UserId, user => user.UserName);
            var responses = await session.Query<SurveyResponse, SurveyResponseIndex>(collection: SurveysConstants.ResponsesCollectionName).ListAsync(TestContext.Current.CancellationToken);

            return responses.Select(response => new FoundResponse(surveys[response.SurveyId], response.UserId is null ? null : users[response.UserId], response)).ToList();
        });

    private sealed record FoundResponse(string Survey, string Person, SurveyResponse Response);
}
