using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Core.Services;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The profitability read model against the golden fixture <c>tests/fixtures/psa/agreements/profitability.json</c>
/// (WP06-T00), written and computed independently of this code.
/// </summary>
public sealed class AgreementProfitabilityGoldenTests
{
    public static TheoryData<string> CaseIds()
    {
        var data = new TheoryData<string>();

        foreach (var item in AgreementFixtures.LoadCases("profitability.json"))
        {
            data.Add(item["id"].GetValue<string>());
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Calculate_MatchesTheGoldenCase(string id)
    {
        // Arrange
        var item = AgreementFixtures.LoadCases("profitability.json").Single(item => item["id"].GetValue<string>() == id);
        var input = item["input"].AsObject();
        var expected = item["expected"].AsObject();
        var model = new AgreementProfitabilityInput
        {
            Currency = input["currency"].GetValue<string>(),
            PeriodStart = AgreementFixtures.Date(input["period"]["start"]).Value,
            PeriodEnd = AgreementFixtures.Date(input["period"]["end"]).Value,
        };
        model.Revenue.AddRange((input["revenue"]?.AsArray() ?? []).Select(line => new ProfitabilityRevenue(line["kind"].GetValue<string>(), AgreementFixtures.Date(line["date"]).Value, Amount(line["amount"]), Currency(line["amount"]), line["billed"].GetValue<bool>())));
        model.Time.AddRange((input["time"]?.AsArray() ?? []).Select(line => new ProfitabilityTime(AgreementFixtures.Date(line["date"]).Value, line["minutes"].GetValue<decimal>(), Amount(line["costRate"]), Currency(line["costRate"]))));
        model.Expenses.AddRange((input["expenses"]?.AsArray() ?? []).Select(line => new ProfitabilityExpense(AgreementFixtures.Date(line["date"]).Value, Amount(line["cost"]), Currency(line["cost"]))));
        model.Parts.AddRange((input["parts"]?.AsArray() ?? []).Select(line => new ProfitabilityPart(AgreementFixtures.Date(line["date"]).Value, AgreementFixtures.Decimal(line["quantity"]), Amount(line["unitCost"]), Currency(line["unitCost"]))));

        // Act
        var result = AgreementProfitabilityCalculator.Calculate(model);

        // Assert
        if (expected["error"] is { } error)
        {
            Assert.Equal(error.GetValue<string>(), result.Error);

            return;
        }

        Assert.Null(result.Error);
        Assert.Equal(Amount(expected["revenue"]), result.Revenue);
        Assert.Equal(
            expected["revenueByKind"].AsObject().Select(pair => (pair.Key, Amount(pair.Value))).OrderBy(pair => pair.Key, StringComparer.Ordinal),
            result.RevenueByKind.Select(pair => (pair.Key, pair.Value)).OrderBy(pair => pair.Key, StringComparer.Ordinal));
        Assert.Equal(Amount(expected["cost"]), result.Cost);
        Assert.Equal((Amount(expected["costByKind"]["time"]), Amount(expected["costByKind"]["expenses"]), Amount(expected["costByKind"]["parts"])), (result.TimeCost, result.ExpenseCost, result.PartsCost));
        Assert.Equal(Amount(expected["grossProfit"]), result.GrossProfit);
        Assert.Equal(expected["minutes"].GetValue<decimal>(), result.Minutes);
        Assert.Equal(expected["effectiveHourlyRate"] is null ? null : (decimal?)Amount(expected["effectiveHourlyRate"]), result.EffectiveHourlyRate);
        Assert.Equal(expected["marginPercent"] is null ? null : (decimal?)AgreementFixtures.Decimal(expected["marginPercent"]), result.MarginPercent);
    }

    [Fact]
    public void GoldenFile_Has17Cases()
        => Assert.Equal(17, AgreementFixtures.LoadCases("profitability.json").Count);

    private static decimal Amount(JsonNode money)
        => AgreementFixtures.Decimal(money["amount"]);

    private static string Currency(JsonNode money)
        => money["currency"].GetValue<string>();
}