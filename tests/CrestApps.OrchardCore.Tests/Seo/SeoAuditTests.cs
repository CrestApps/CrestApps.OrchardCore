using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Audits.Checks;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Seo;

public sealed class SeoAuditTests
{
    private static readonly PassThroughStringLocalizer<SeoCheckBase> _localizer = new();

    [Theory]
    [InlineData("cat", 1)]
    [InlineData("banana", 3)]
    [InlineData("make", 1)]
    [InlineData("table", 2)]
    public void CountSyllables_CountsTheVowelGroups(string word, int expected)
    {
        // Act
        var syllables = TextStatistics.CountSyllables(word);

        // Assert
        Assert.Equal(expected, syllables);
    }

    [Fact]
    public void Measure_WhenTheTextIsShort_LeavesTheReadingEaseOut()
    {
        // Act
        var statistics = TextStatistics.Measure("A short text. It has few words.", "en-US");

        // Assert
        Assert.Equal(7, statistics.Words);
        Assert.Equal(2, statistics.Sentences);
        Assert.Null(statistics.ReadingEase);
    }

    [Fact]
    public void Measure_WhenTheTextIsNotEnglish_LeavesTheReadingEaseOut()
    {
        // Arrange
        var text = string.Join(' ', Enumerable.Repeat("Le chat dort sur le tapis rouge.", 12));

        // Act
        var statistics = TextStatistics.Measure(text, "fr-FR");

        // Assert
        Assert.True(statistics.Words >= 50);
        Assert.Null(statistics.ReadingEase);
    }

    [Fact]
    public void Measure_ScoresPlainTextEasierThanDenseText()
    {
        // Arrange
        var plain = string.Join(' ', Enumerable.Repeat("The cat sat on the mat. It was a good day.", 8));
        var dense = string.Join(' ', Enumerable.Repeat("Organizational communication necessitates comprehensive institutional understanding of interdependent administrative responsibilities.", 8));

        // Act
        var plainEase = TextStatistics.Measure(plain, "en").ReadingEase;
        var denseEase = TextStatistics.Measure(dense, "en").ReadingEase;

        // Assert
        Assert.NotNull(plainEase);
        Assert.NotNull(denseEase);
        Assert.True(plainEase > 80, $"Plain text scored {plainEase}.");
        Assert.True(denseEase < 30, $"Dense text scored {denseEase}.");
    }

    [Fact]
    public void Score_WhenEveryCheckPasses_Gives100()
    {
        // Arrange
        var results = new[]
        {
            (SeoLens.Seo, SeoCheckSeverity.Major, SeoCheckResult.Pass("ok")),
            (SeoLens.Seo | SeoLens.Geo, SeoCheckSeverity.Minor, SeoCheckResult.Pass("ok")),
        };

        // Act
        var score = SeoScoring.Score(SeoLens.Seo, results);

        // Assert
        Assert.Equal(100, score);
    }

    [Fact]
    public void Score_WeighsChecksBySeverity()
    {
        // Arrange: a major check (5) passes and a minor one (2) fails, so 5 of 7.
        var results = new[]
        {
            (SeoLens.Seo, SeoCheckSeverity.Major, SeoCheckResult.Pass("ok")),
            (SeoLens.Seo, SeoCheckSeverity.Minor, SeoCheckResult.Fail("no", "fix")),
        };

        // Act
        var score = SeoScoring.Score(SeoLens.Seo, results);

        // Assert
        Assert.Equal(71, score);
    }

    [Fact]
    public void Score_WhenACriticalCheckFails_CapsTheScore()
    {
        // Arrange
        var results = new List<(SeoLens, SeoCheckSeverity, SeoCheckResult)>
        {
            (SeoLens.Seo, SeoCheckSeverity.Critical, SeoCheckResult.Fail("no", "fix")),
        };

        results.AddRange(Enumerable.Repeat((SeoLens.Seo, SeoCheckSeverity.Major, SeoCheckResult.Pass("ok")), 20));

        // Act
        var score = SeoScoring.Score(SeoLens.Seo, results);

        // Assert
        Assert.Equal(SeoScoring.CriticalCap, score);
    }

    [Fact]
    public void Score_LeavesOutChecksOfOtherLensesAndChecksThatDoNotApply()
    {
        // Arrange
        var results = new[]
        {
            (SeoLens.Geo, SeoCheckSeverity.Major, SeoCheckResult.Fail("no", "fix")),
            (SeoLens.Seo, SeoCheckSeverity.Major, SeoCheckResult.NotApplicable),
        };

        // Act
        var score = SeoScoring.Score(SeoLens.Seo, results);

        // Assert
        Assert.Null(score);
    }

    [Theory]
    [InlineData(100, "A")]
    [InlineData(90, "A")]
    [InlineData(89, "B")]
    [InlineData(75, "B")]
    [InlineData(60, "C")]
    [InlineData(40, "D")]
    [InlineData(39, "F")]
    [InlineData(null, null)]
    public void Grade_FollowsTheBands(int? score, string expected)
    {
        // Act
        var grade = SeoScoring.Grade(score);

        // Assert
        Assert.Equal(expected, grade);
    }

    [Fact]
    public async Task TitleCheck_WhenThePageHasNoTitle_Fails()
    {
        // Arrange
        var check = new TitleCheck(_localizer);
        var context = CreateContext(new SeoPage());

        // Act
        var result = await check.EvaluateAsync(context);

        // Assert
        Assert.Equal(SeoCheckStatus.Failed, result.Status);
    }

    [Fact]
    public async Task TitleCheck_WhenTheTitleIsShortAndMissesTheKeyphrase_WarnsOfBoth()
    {
        // Arrange
        var check = new TitleCheck(_localizer);
        var context = CreateContext(new SeoPage { Title = "Home" });
        context.FocusKeyphrase = "garden tools";

        // Act
        var result = await check.EvaluateAsync(context);

        // Assert
        Assert.Equal(SeoCheckStatus.Warning, result.Status);
        Assert.Contains("short", result.Message, StringComparison.Ordinal);
        Assert.Contains("keyphrase", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TitleCheck_WhenTheTitleFitsAndHoldsTheKeyphrase_Passes()
    {
        // Arrange
        var check = new TitleCheck(_localizer);
        var context = CreateContext(new SeoPage { Title = "Garden tools: how to choose the right ones" });
        context.FocusKeyphrase = "garden tools";

        // Act
        var result = await check.EvaluateAsync(context);

        // Assert
        Assert.Equal(SeoCheckStatus.Passed, result.Status);
    }

    [Fact]
    public async Task DirectAnswerCheck_WhenAQuestionIsAnsweredShortly_Passes()
    {
        // Arrange
        var check = new DirectAnswerCheck(_localizer);
        var page = new SeoPage
        {
            Headings = [new SeoPageHeading(1, "Garden tools"), new SeoPageHeading(2, "What is a hoe?")],
            Blocks = [new SeoPageBlock("p", Words(35), 1)],
        };

        // Act
        var result = await check.EvaluateAsync(CreateContext(page));

        // Assert
        Assert.Equal(SeoCheckStatus.Passed, result.Status);
    }

    [Fact]
    public async Task DirectAnswerCheck_WhenTheAnswerIsALongParagraph_DoesNotPass()
    {
        // Arrange
        var check = new DirectAnswerCheck(_localizer);
        var page = new SeoPage
        {
            Headings = [new SeoPageHeading(1, "Garden tools"), new SeoPageHeading(2, "What is a hoe?")],
            Blocks = [new SeoPageBlock("p", Words(200), 1)],
        };

        // Act
        var result = await check.EvaluateAsync(CreateContext(page));

        // Assert
        Assert.NotEqual(SeoCheckStatus.Passed, result.Status);
        Assert.NotEqual(SeoCheckStatus.NotApplicable, result.Status);
    }

    [Fact]
    public async Task DirectAnswerCheck_WhenThePageHasNoParagraph_DoesNotApply()
    {
        // Arrange
        var check = new DirectAnswerCheck(_localizer);

        // Act
        var result = await check.EvaluateAsync(CreateContext(new SeoPage()));

        // Assert
        Assert.Equal(SeoCheckStatus.NotApplicable, result.Status);
    }

    [Fact]
    public void WithEvidence_KeepsAtMost20ShortItems()
    {
        // Arrange
        var evidence = Enumerable.Range(0, 30).Select(index => new string('x', 500) + index);

        // Act
        var result = SeoCheckResult.Warn("message", "recommendation").WithEvidence(evidence);

        // Assert
        Assert.Equal(20, result.Evidence.Count);
        Assert.All(result.Evidence, item => Assert.True(item.Length <= 300));
    }

    [Fact]
    public void AddHistory_KeepsOnePointADayAndTheLatestWins()
    {
        // Arrange
        var audit = new global::CrestApps.OrchardCore.Seo.Models.SeoPageAudit
        {
            AuditedUtc = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
            Scores = new Dictionary<string, int?> { ["Seo"] = 50 },
        };

        global::CrestApps.OrchardCore.Seo.Audits.SeoAuditService.AddHistory(audit);

        audit.AuditedUtc = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc);
        audit.Scores = new Dictionary<string, int?> { ["Seo"] = 70 };

        // Act
        global::CrestApps.OrchardCore.Seo.Audits.SeoAuditService.AddHistory(audit);

        // Assert
        var point = Assert.Single(audit.History);
        Assert.Equal(70, point.Scores["Seo"]);
    }

    private static SeoAuditContext CreateContext(SeoPage page)
        => new(new ContentItem(), page, "https://example.com/")
        {
            Culture = "en-US",
            Statistics = TextStatistics.Measure(page.Text, "en-US"),
        };

    private static string Words(int count)
        => string.Join(' ', Enumerable.Repeat("word", count)) + ".";
}
