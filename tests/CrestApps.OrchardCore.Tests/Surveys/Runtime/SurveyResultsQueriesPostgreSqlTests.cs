using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using CrestApps.OrchardCore.Tests.Utilities;

namespace CrestApps.OrchardCore.Tests.Surveys.Runtime;

/// <summary>
/// The results queries and the answer aggregates on a real PostgreSQL, with every filter that takes a list: surveys,
/// versions, statuses and responses.
/// </summary>
public sealed class SurveyResultsQueriesPostgreSqlTests
{
    private const string Skip = PostgreSqlTestSchema.Missing;

    /// <summary>
    /// Gets whether a PostgreSQL server is given.
    /// </summary>
    public static bool IsPostgreSqlAvailable => PostgreSqlTestSchema.IsAvailable;

    [Fact(Skip = Skip, SkipUnless = nameof(IsPostgreSqlAvailable))]
    public async Task ResultsQueries_OnPostgreSql_FilterByListsOfSurveysVersionsAndStatuses()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var store = await CreateStoreAsync();
        await SurveyResultsQueriesSqlServerTests.SeedAsync(store);
        await using var session = store.OpenSession();
        var queries = new SurveyResultsQueries(session);

        // Act
        var activity = await queries.CountActivityAsync(["survey1", "other"], null, null, cancellationToken);
        var version = await queries.ListRowsAsync(new SurveyResultsScope { SurveyId = "survey1", VersionNumbers = [1, 7] }, cancellationToken);
        var otherVersion = await queries.ListRowsAsync(new SurveyResultsScope { SurveyId = "survey1", VersionNumbers = [7] }, cancellationToken);
        var completed = await queries.CountByStatusAsync(new SurveyResultsScope { SurveyId = "survey1", Statuses = [SurveyResponseStatus.Completed] }, cancellationToken);
        var notCompleted = await queries.ListRowsAsync(new SurveyResultsScope { SurveyId = "survey1", ExcludedStatuses = [SurveyResponseStatus.Completed] }, cancellationToken);

        // Assert
        Assert.Equal((3L, 1L), activity["survey1"]);
        Assert.DoesNotContain("other", activity.Keys);
        Assert.Equal(["r1", "r2", "r3", "r4"], version.Select(row => row.ResponseId).Order(StringComparer.Ordinal));
        Assert.Empty(otherVersion);
        Assert.Equal(3, Assert.Single(completed).Value);
        Assert.Equal("r4", Assert.Single(notCompleted).ResponseId);
    }

    [Fact(Skip = Skip, SkipUnless = nameof(IsPostgreSqlAvailable))]
    public async Task AnswerAggregates_OnPostgreSql_FilterByListsOfVersionsAndResponses()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var store = await CreateStoreAsync();
        await SurveyResultsQueriesSqlServerTests.SeedAsync(store);
        await using var session = store.OpenSession();
        var aggregates = new SurveyAnswerAggregates(session);
        var filter = new SurveyAnswerFilter { SurveyId = "survey1", VersionNumbers = [1], ResponseIds = ["r1", "r3"] };

        // Act
        var responses = await aggregates.CountResponsesAsync(filter, cancellationToken);
        var answered = await aggregates.CountAnsweredAsync(filter, "q1", cancellationToken);
        var choices = await aggregates.CountChoicesAsync(filter, "q1", cancellationToken);
        var statistics = await aggregates.NumberStatisticsAsync(filter, "q2", cancellationToken: cancellationToken);

        // Assert
        Assert.Equal(2, responses);
        Assert.Equal(2, answered);
        Assert.Equal(1, choices[string.Empty]["red"]);
        Assert.Equal(1, choices[string.Empty]["blue"]);
        Assert.Equal(2, statistics.Count);
        Assert.Equal(9m, statistics.Max);
    }

    private static async Task<ResultsSqliteStore> CreateStoreAsync()
    {
        var schema = await PostgreSqlTestSchema.CreateAsync();

        return await ResultsSqliteStore.CreateAsync(schema.Use, schema.DisposeAsync);
    }
}
