using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Tests.Rates;

/// <summary>
/// The rate calculator against the golden fixtures in <c>tests/fixtures/psa/rates/precedence.json</c> (WP03-T00),
/// which were written and computed independently of this code. Each case's cards, request and exchange rates go in as
/// written; the bill rate, the deciding card and the multiplier's base card, or the error, must come out as written.
/// </summary>
public sealed class RatePrecedenceGoldenTests
{
    public static TheoryData<string> CaseIds()
    {
        var data = new TheoryData<string>();

        foreach (var item in LoadCases())
        {
            data.Add(item["id"].GetValue<string>());
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public async Task Resolve_MatchesTheGoldenCase(string id)
    {
        // Arrange
        var item = LoadCases().Single(item => item["id"].GetValue<string>() == id);
        var input = item["input"].AsObject();
        var expected = item["expected"].AsObject();
        var request = ToRequest(input, item["timeZone"].GetValue<string>());
        var cards = input["cards"].AsArray().Select(card => ToCard(card.AsObject())).ToList();
        var rates = (input["exchangeRates"]?.AsArray() ?? [])
            .Select(rate => (From: rate["from"].GetValue<string>(), To: rate["to"].GetValue<string>(), Date: DateOnly.Parse(rate["date"].GetValue<string>(), CultureInfo.InvariantCulture), Rate: Decimal(rate["rate"])))
            .ToList();

        // Act
        var result = await RateCalculator.CalculateAsync(request, input["stageBillable"]?.GetValue<bool>() ?? true, cards, (from, to, date) => ValueTask.FromResult(Exchange(rates, from, to, date)));

        // Assert
        if (expected["error"] is { } error)
        {
            Assert.Equal(error.GetValue<string>(), result.Error);

            return;
        }

        Assert.Null(result.Error);
        Assert.Equal(Decimal(expected["billRate"]["amount"]), result.BillRate.Amount);
        Assert.Equal(expected["billRate"]["currency"].GetValue<string>(), result.BillRate.Currency);
        Assert.Equal(expected["sourceCard"]?.GetValue<string>(), result.SourceCardId);

        if (expected["baseCard"] is { } baseCard)
        {
            Assert.Equal(baseCard.GetValue<string>(), result.BaseCardId);
        }
    }

    [Fact]
    public void GoldenFile_Has78Cases()
        => Assert.Equal(78, LoadCases().Count);

    // The Exchange Rates rule the fixtures assume: the latest rate of the pair on or before the day, else the inverse of
    // the latest rate of the opposite pair.
    private static decimal? Exchange(List<(string From, string To, DateOnly Date, decimal Rate)> rates, string from, string to, DateOnly date)
    {
        if (rates.Where(rate => rate.From == from && rate.To == to && rate.Date <= date).OrderByDescending(rate => rate.Date).Select(rate => (decimal?)rate.Rate).FirstOrDefault() is { } direct)
        {
            return direct;
        }

        return rates.Where(rate => rate.From == to && rate.To == from && rate.Date <= date).OrderByDescending(rate => rate.Date).Select(rate => (decimal?)(1m / rate.Rate)).FirstOrDefault();
    }

    private static RateRequest ToRequest(JsonObject input, string timeZone)
    {
        var request = new RateRequest
        {
            WorkRoleId = input["workRole"]?.GetValue<string>(),
            TimeStageId = input["stage"]?.GetValue<string>(),
            Party = input["account"]?.GetValue<string>() is { } account ? new RecordRef("Account", account) : default,
            Agreement = input["agreement"]?.GetValue<string>() is { } agreement ? new RecordRef("Agreement", agreement) : default,
            Project = input["project"]?.GetValue<string>() is { } project ? new RecordRef("Project", project) : default,
            Currency = input["currency"]?.GetValue<string>(),
            EntryOverride = input["entryOverride"] is JsonObject money ? new RateAmount(Decimal(money["amount"]), money["currency"].GetValue<string>()) : null,
        };

        if (input["date"] is { } date)
        {
            request.Date = DateOnly.Parse(date.GetValue<string>(), CultureInfo.InvariantCulture);
        }
        else
        {
            var start = DateTimeOffset.Parse(input["workStart"].GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
            var local = TimeZoneInfo.ConvertTime(start, TimeZoneInfo.FindSystemTimeZoneById(timeZone));

            request.Date = DateOnly.FromDateTime(local.DateTime);
        }

        return request;
    }

    private static RateCard ToCard(JsonObject card)
    {
        var scope = card["scope"].GetValue<string>();
        var colon = scope.IndexOf(':', StringComparison.Ordinal);
        var kind = colon < 0 ? scope : scope[..colon];
        var id = colon < 0 ? null : scope[(colon + 1)..];

        return new RateCard
        {
            ItemId = card["id"].GetValue<string>(),
            Name = card["id"].GetValue<string>(),
            ScopeKind = kind,
            Scope = id is null ? default : new RecordRef(kind == RatesConstants.ScopeKinds.Party ? "Account" : kind, id),
            Currency = card["currency"].GetValue<string>(),
            Status = card["status"] is { } status ? Enum.Parse<RateCardStatus>(status.GetValue<string>()) : RateCardStatus.Active,
            EffectiveFrom = card["effectiveFrom"] is { } from ? DateOnly.Parse(from.GetValue<string>(), CultureInfo.InvariantCulture) : DateOnly.MinValue,
            EffectiveTo = card["effectiveTo"] is { } to ? DateOnly.Parse(to.GetValue<string>(), CultureInfo.InvariantCulture) : null,
            DefaultRate = card["defaultRate"] is { } defaultRate ? Decimal(defaultRate) : null,
            Lines = (card["lines"]?.AsArray() ?? []).Select(line => new RateLine
            {
                WorkRoleId = line["workRole"]?.GetValue<string>(),
                TimeStageId = line["stage"]?.GetValue<string>(),
                Kind = Enum.Parse<RateLineKind>(line["kind"].GetValue<string>()),
                Value = Decimal(line["value"]),
            }).ToList(),
        };
    }

    private static decimal Decimal(JsonNode node)
        => decimal.Parse(node.GetValue<string>(), NumberStyles.Number, CultureInfo.InvariantCulture);

    private static List<JsonObject> LoadCases()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "rates", "precedence.json");

            if (File.Exists(path))
            {
                return JsonNode.Parse(File.ReadAllText(path))["cases"].AsArray().Select(item => item.AsObject()).ToList();
            }
        }

        throw new FileNotFoundException("tests/fixtures/psa/rates/precedence.json was not found above the test output folder.");
    }
}
