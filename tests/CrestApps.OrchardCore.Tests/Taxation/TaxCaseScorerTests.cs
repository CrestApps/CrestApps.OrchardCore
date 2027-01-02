namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The score of the held-back tax cases: a wrong figure lowers it, and it never says what a case is.
/// </summary>
public sealed class TaxCaseScorerTests
{
    private const string Cases =
        """
        [
          { "jurisdiction": "US", "expected": { "US-SS-EE": 62, "US-MED-EE": 14.5 },
            "request": { "registeredJurisdictions": ["US"], "homeJurisdictions": ["US"], "workJurisdictions": ["US"], "payDate": "2027-03-05", "periodsPerYear": 52, "currency": "USD",
              "income": { "IncomeTax": 1000, "SocialInsurance": 1000, "Unemployment": 1000 } } },
          { "jurisdiction": "US", "expected": { "US-FUTA": 0.6 },
            "request": { "registeredJurisdictions": ["US"], "homeJurisdictions": ["US"], "workJurisdictions": ["US"], "payDate": "2027-03-05", "periodsPerYear": 52, "currency": "USD",
              "income": { "IncomeTax": 100, "SocialInsurance": 100, "Unemployment": 100 } } }
        ]
        """;

    [Fact]
    public async Task ACase_PassesWithTheShippedRules()
    {
        var scores = await TaxCaseScorer.ScoreAsync(ShippedTaxRules.Read("united-states-2027").Provider(), TaxCaseScorer.Read(Cases), TestContext.Current.CancellationToken);

        Assert.Equal((2, 2), scores["US"]);
    }

    [Fact]
    public async Task AWrongRate_LowersTheScore_AndTheReportHoldsNoFigureOfTheCase()
    {
        var shipped = ShippedTaxRules.Read("united-states-2027");

        shipped.Rules.Single(rule => rule.TaxCode == "US-SS-EE").Rate = 6.3m;

        var scores = await TaxCaseScorer.ScoreAsync(shipped.Provider(), TaxCaseScorer.Read(Cases), TestContext.Current.CancellationToken);

        Assert.Equal("US: 1 of 2", TaxCaseScorer.Report(scores));
    }

    [Fact]
    public async Task ATaxThatCouldNotBeWorkedOut_IsNotPassedAsNothing()
    {
        var shipped = ShippedTaxRules.Read("united-states-2027");

        shipped.Rules.RemoveAll(rule => rule.TaxCode == "US-SS-EE");

        var cases = TaxCaseScorer.Read(Cases);

        cases[0].Expected = new() { ["US-SS-EE"] = 0 };

        Assert.Equal((1, 2), (await TaxCaseScorer.ScoreAsync(shipped.Provider(), cases, TestContext.Current.CancellationToken))["US"]);
    }

    /// <summary>
    /// Scores the cases of the folder in PAYROLL_TAX_CASES, for whoever keeps them; skipped without one.
    /// </summary>
    [Fact]
    public async Task HeldBackCases_AreScored()
    {
        var folder = Environment.GetEnvironmentVariable(TaxCaseScorer.FolderVariable);

        if (string.IsNullOrEmpty(folder))
        {
            Assert.Skip("No held-back cases: PAYROLL_TAX_CASES names no folder.");
        }

        var cases = Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal).SelectMany(path => TaxCaseScorer.Read(File.ReadAllText(path))).ToList();
        var scores = await TaxCaseScorer.ScoreAsync(ShippedTaxRules.Read([.. ShippedTaxRules.Names()]).Provider(), cases, TestContext.Current.CancellationToken);
        var report = TaxCaseScorer.Report(scores);

        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(scores.Values.All(score => score.Passed == score.Total), report);
    }
}
