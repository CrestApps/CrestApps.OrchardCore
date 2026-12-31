using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Reports;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Surveys.Results;

/// <summary>
/// The survey results report: one section per question from its analyzer, and nothing shown for an anonymous survey
/// with fewer responses than its minimum group size.
/// </summary>
public sealed class SurveyResultsReportTests : IAsyncLifetime
{
    private static readonly DateTime _day = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);

    private ResultsSqliteStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _store = await ResultsSqliteStore.CreateAsync();

        await using var session = _store.OpenSession();
        await SaveSurveyAsync(session, "open", AnonymityMode.Identified, responses: 2);
        await SaveSurveyAsync(session, "anon", AnonymityMode.Anonymous, responses: 2);
        await session.SaveChangesAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task RunAsync_AddsTheSectionsOfEachQuestionsAnalyzer()
    {
        // Arrange
        await using var session = _store.OpenSession();
        var report = Report(session);

        // Act
        var document = await report.RunAsync(Context("open"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("2", document.Sections[0].Metrics[0].Value);
        var section = Assert.Single(document.Sections, section => section.Title == "color");
        Assert.Equal(ReportSectionKind.Bars, section.Kind);
        Assert.Equal(["red: 1", "blue: 1"], section.Bars.Select(bar => $"{bar.Label}: {bar.Value}"));
    }

    // Screened-out people did all that was asked of them, so they don't lower the completion rate. A few of them in an
    // anonymous survey are too small a group to show, and the rate must not tell how many there are.
    [Theory]
    [InlineData(AnonymityMode.Identified, 0, 1, null, "75")]
    [InlineData(AnonymityMode.Identified, 1, 0, "1", "100")]
    [InlineData(AnonymityMode.Identified, 1, 1, "1", "75")]
    [InlineData(AnonymityMode.Anonymous, 1, 0, null, "75")]
    public async Task RunAsync_ScreenedOutResponses_AreCountedApart(AnonymityMode anonymity, int screenedOut, int abandoned, string shown, string rate)
    {
        // Arrange: a site floor of five responses a group, met by the completed ones of the anonymous survey.
        var cancellationToken = TestContext.Current.CancellationToken;
        var completed = anonymity == AnonymityMode.Anonymous ? 6 : 3;
        var others = anonymity == AnonymityMode.Anonymous ? 2 : 1;

        await using (var write = _store.OpenSession())
        {
            await SaveSurveyAsync(write, "screened", anonymity, completed);
            await write.SaveChangesAsync(cancellationToken);
            var version = ResultsSqliteStore.Version("screened-v1", "screened", 1, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"));
            var statuses = Enumerable.Repeat(SurveyResponseStatus.ScreenedOut, screenedOut * others).Concat(Enumerable.Repeat(SurveyResponseStatus.Abandoned, abandoned));

            foreach (var (status, index) in statuses.Select((status, index) => (status, index)))
            {
                await write.SaveAsync(ResultsSqliteStore.Response($"screened-x{index}", version, status, _day), false, SurveysConstants.ResponsesCollectionName, cancellationToken);
            }

            await write.SaveChangesAsync(cancellationToken);
        }

        await using var session = _store.OpenSession();

        // Act
        var document = await Report(session).RunAsync(Context("screened"), cancellationToken);

        // Assert
        var metrics = document.Sections[0].Metrics;
        Assert.Equal(shown, metrics.SingleOrDefault(metric => metric.Label == "Screened out")?.Value);
        Assert.StartsWith(rate, metrics.Single(metric => metric.Label == "Completion rate").Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, null, "54")]
    [InlineData(0, null, "60")]
    [InlineData(5, "9", "100")]
    public async Task RunAsync_WithTestResponses_CountsOnlyRealOnesTowardTheScreenedOutGroupSize(int screenedOut, string shown, string rate)
    {
        // Arrange: an author's own test runs must not pad a group of real people that is too small to show.
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var write = _store.OpenSession())
        {
            await SaveSurveyAsync(write, "padded", AnonymityMode.Anonymous, 6);
            var version = ResultsSqliteStore.Version("padded-v1", "padded", 1, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"));

            for (var index = 0; index < screenedOut + 4; index++)
            {
                var response = ResultsSqliteStore.Response($"padded-x{index}", version, SurveyResponseStatus.ScreenedOut, _day);
                response.IsTest = index >= screenedOut;
                await write.SaveAsync(response, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
            }

            await write.SaveChangesAsync(cancellationToken);
        }

        await using var session = _store.OpenSession();
        var context = Context("padded");
        context.Filter.Set(SurveyReportKeys.IncludeTest, true);

        // Act
        var document = await Report(session).RunAsync(context, cancellationToken);

        // Assert
        var metrics = document.Sections[0].Metrics;
        Assert.Equal(shown, metrics.SingleOrDefault(metric => metric.Label == "Screened out")?.Value);
        Assert.StartsWith(rate, metrics.Single(metric => metric.Label == "Completion rate").Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_AnAnonymousSurveyWithTooFewResponses_ShowsNothing()
    {
        // Arrange
        await using var session = _store.OpenSession();
        var report = Report(session);

        // Act
        var document = await report.RunAsync(Context("anon"), TestContext.Current.CancellationToken);

        // Assert
        var section = Assert.Single(document.Sections);
        Assert.Empty(section.Metrics);
        Assert.Contains("anonymous", section.EmptyMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_SegmentedByACarriedForwardQuestion_SplitsByTheSourceQuestionsChoices()
    {
        // Arrange: "again" offers the choices of "color" and has none of its own.
        var cancellationToken = TestContext.Current.CancellationToken;
        var carried = new SurveyQuestion { Id = "q2", Name = "again", Title = "again", ControlType = ResultsTestControlHandler.Name, ChoicesFrom = "q1" };
        var version = ResultsSqliteStore.Version("seg-v1", "seg", 1, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"), carried);

        await using (var write = _store.OpenSession())
        {
            await write.SaveAsync(new Survey { ItemId = "seg", Name = "seg", Title = "seg", Status = SurveyStatus.Open, PublishedVersionId = version.ItemId, PublishedVersionNumber = 1 }, false, SurveysConstants.CollectionName, cancellationToken);
            await write.SaveAsync(version, false, SurveysConstants.CollectionName, cancellationToken);
            await write.SaveChangesAsync(cancellationToken);

            foreach (var (id, color, again) in new[] { ("seg-r1", "red", "blue"), ("seg-r2", "blue", "blue"), ("seg-r3", "red", "red") })
            {
                await write.SaveAsync(ResultsSqliteStore.Response(id, version, SurveyResponseStatus.Completed, _day, ("q1", new SurveyAnswer { Values = [color] }), ("q2", new SurveyAnswer { Values = [again] })), false, SurveysConstants.ResponsesCollectionName, cancellationToken);
            }

            await write.SaveChangesAsync(cancellationToken);
        }

        await using var session = _store.OpenSession();
        var byAgain = Context("seg");
        byAgain.Filter.Set(SurveyReportKeys.SegmentQuestionId, "q2");
        var byColor = Context("seg");
        byColor.Filter.Set(SurveyReportKeys.SegmentQuestionId, "q1");

        // Act
        var splitByAgain = await Report(session).RunAsync(byAgain, cancellationToken);
        var splitByColor = await Report(session).RunAsync(byColor, cancellationToken);

        // Assert: "color" is split by the two choices of "again", which are the choices of "color"; split by "color",
        // "again" lists those choices as its answers.
        var table = Assert.Single(splitByAgain.Sections, section => section.Title == "color by again");
        Assert.Equal(["Answer", "RED", "BLUE"], table.Columns.Select(column => column.Label));
        Assert.Equal(["RED", "BLUE"], table.Rows.Select(row => row.Cells[0]));
        var carriedTable = Assert.Single(splitByColor.Sections, section => section.Title == "again by color");
        Assert.Equal(["RED", "BLUE"], carriedTable.Rows.Select(row => row.Cells[0]));
    }

    [Fact]
    public async Task RunAsync_WithoutASurvey_AsksToChooseOne()
    {
        // Arrange
        await using var session = _store.OpenSession();
        var report = Report(session);
        var context = new ReportContext(new ReportFilter { ReportName = SurveyReportNames.Results }) { User = TestSecurity.User("kim") };

        // Act
        var document = await report.RunAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(Assert.Single(document.Sections).EmptyMessage);
    }

    [Fact]
    public async Task TheTrendReport_StartsWeeksOnTheSitesFirstDay_NotTheViewersCulture()
    {
        // Arrange: answers on a Sunday and the Monday after. The site's weeks start on Monday; the viewer's culture
        // (en-US) starts them on Sunday.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using (var write = _store.OpenSession())
        {
            var version = ResultsSqliteStore.Version("trend-v1", "trend", 1, ResultsSqliteStore.NumberQuestion("q1", "rating"));
            await write.SaveAsync(new Survey { ItemId = "trend", Name = "trend", Title = "trend", Status = SurveyStatus.Open, PublishedVersionId = version.ItemId, PublishedVersionNumber = 1, Access = new SurveyAccessSettings() }, false, SurveysConstants.CollectionName, cancellationToken);
            await write.SaveAsync(version, false, SurveysConstants.CollectionName, cancellationToken);
            await write.SaveChangesAsync(cancellationToken);
            await write.SaveAsync(ResultsSqliteStore.Response("trend-sunday", version, SurveyResponseStatus.Completed, new DateTime(2026, 11, 8, 12, 0, 0, DateTimeKind.Utc), ("q1", new SurveyAnswer { Number = 4 })), false, SurveysConstants.ResponsesCollectionName, cancellationToken);
            await write.SaveAsync(ResultsSqliteStore.Response("trend-monday", version, SurveyResponseStatus.Completed, new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc), ("q1", new SurveyAnswer { Number = 2 })), false, SurveysConstants.ResponsesCollectionName, cancellationToken);
            await write.SaveChangesAsync(cancellationToken);
        }

        await using var session = _store.OpenSession();
        var services = new ServiceCollection()
            .AddSingleton(Data(session))
            .AddSingleton(new SurveyResultsQueries(session))
            .AddSingleton(RecipeRoundTrip.Localizer<SurveyTrendReport>())
            .AddSingleton<ISurveyWeekStartProvider>(new MondayWeekStart())
            .BuildServiceProvider();
        var report = ActivatorUtilities.CreateInstance<SurveyTrendReport>(services);
        var filter = new ReportFilter { ReportName = SurveyReportNames.Trend };
        filter.Set(SurveyReportKeys.SurveyId, "trend");
        filter.Set(SurveyReportKeys.TrendQuestionId, "q1");
        filter.Set(SurveyReportKeys.TrendPeriod, "week");
        var culture = System.Globalization.CultureInfo.CurrentCulture;

        // Act
        ReportDocument document;

        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            document = await report.RunAsync(new ReportContext(filter) { User = TestSecurity.User("kim") }, cancellationToken);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }

        // Assert: the Sunday answer falls in the week before the Monday answer.
        var table = Assert.Single(document.Sections);
        Assert.Equal(2, table.Rows.Count);
    }

    private static SurveyReportData Data(ISession session)
    {
        var authorization = TestSecurity.Granting(SurveysPermissions.ViewSurveyResponses, SurveysPermissions.ViewOwnSurveyResponses);
        var services = new ServiceCollection().BuildServiceProvider();

        return new SurveyReportData(
            new SurveyStore(session),
            new SurveyVersionStore(session),
            authorization,
            services,
            new FixedOffsetLocalClock(() => _day, TimeSpan.Zero),
            new SurveyRespondentNames(services, RecipeRoundTrip.Localizer<SurveyRespondentNames>()),
            RecipeRoundTrip.Localizer<SurveyReportData>(),
            new SurveyAccessScopes(authorization, [], new SurveyIndexReader(session, new SurveyStore(session))),
            new SurveyIndexReader(session, new SurveyStore(session)));
    }

    private sealed class MondayWeekStart : ISurveyWeekStartProvider
    {
        public Task<DayOfWeek> GetFirstDayOfWeekAsync()
            => Task.FromResult(DayOfWeek.Monday);
    }

    private static SurveyResultsReport Report(ISession session)
    {
        var authorization = TestSecurity.Granting(SurveysPermissions.ViewSurveyResponses, SurveysPermissions.ViewOwnSurveyResponses);
        var services = new ServiceCollection().BuildServiceProvider();
        var data = new SurveyReportData(
            new SurveyStore(session),
            new SurveyVersionStore(session),
            authorization,
            services,
            new FixedOffsetLocalClock(() => _day, TimeSpan.Zero),
            new SurveyRespondentNames(services, RecipeRoundTrip.Localizer<SurveyRespondentNames>()),
            RecipeRoundTrip.Localizer<SurveyReportData>(),
            new SurveyAccessScopes(authorization, [], new SurveyIndexReader(session, new SurveyStore(session))),
            new SurveyIndexReader(session, new SurveyStore(session)));
        var options = new SurveyControlOptions();
        options.Controls[ResultsTestControlHandler.Name] = new SurveyControlDescriptor
        {
            Name = ResultsTestControlHandler.Name,
            Capabilities = SurveyControlCapabilities.Answerable | SurveyControlCapabilities.UsesChoices | SurveyControlCapabilities.Aggregatable,
        };

        var registry = new SurveyControlRegistry(Options.Create(options), [new ResultsTestControlHandler()], [], [new CountingAnalyzer()]);

        return new SurveyResultsReport(data, new SurveyResultsQueries(session), new SurveyAnswerAggregates(session), registry, RecipeRoundTrip.Localizer<SurveyResultsReport>());
    }

    private static ReportContext Context(string surveyId)
    {
        var filter = new ReportFilter { ReportName = SurveyReportNames.Results };
        filter.Set(SurveyReportKeys.SurveyId, surveyId);

        return new ReportContext(filter) { User = TestSecurity.User("kim") };
    }

    private static async Task SaveSurveyAsync(ISession session, string id, AnonymityMode anonymity, int responses)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var version = ResultsSqliteStore.Version(id + "-v1", id, 1, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"));

        await session.SaveAsync(new Survey
        {
            ItemId = id,
            Name = id,
            Title = id,
            Status = SurveyStatus.Open,
            PublishedVersionId = version.ItemId,
            PublishedVersionNumber = 1,
            Access = new SurveyAccessSettings { Anonymity = anonymity, MinimumGroupSize = 5 },
        }, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(version, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        for (var index = 0; index < responses; index++)
        {
            var response = ResultsSqliteStore.Response($"{id}-r{index}", version, SurveyResponseStatus.Completed, _day, ("q1", new SurveyAnswer { Values = [index % 2 == 0 ? "red" : "blue"] }));
            await session.SaveAsync(response, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        }
    }

    private sealed class CountingAnalyzer : ISurveyControlAnalyzer
    {
        public string ControlType => ResultsTestControlHandler.Name;

        public async Task<SurveyQuestionSummary> SummarizeAsync(SurveyQuestion question, SurveyAnalysisContext context, CancellationToken cancellationToken)
        {
            var counts = await context.Aggregates.CountChoicesAsync(context.Filter, question.Id, cancellationToken);

            return new SurveyQuestionSummary
            {
                QuestionId = question.Id,
                ChoiceCounts = counts.GetValueOrDefault(string.Empty)?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? [],
            };
        }

        public IEnumerable<ReportSection> ToReportSections(SurveyQuestion question, SurveyQuestionSummary summary, SurveyAnalysisContext context)
        {
            yield return ReportSection.ForBars(question.Name, question.Choices.Select(choice => new ReportBar(choice.Id, summary.ChoiceCounts.GetValueOrDefault(choice.Id).ToString(System.Globalization.CultureInfo.InvariantCulture), 0)));
        }
    }
}
