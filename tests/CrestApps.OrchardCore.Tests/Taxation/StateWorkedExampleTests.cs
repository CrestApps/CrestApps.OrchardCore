using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The worked examples the states print in their withholding guides, with the shipped rules and the certificate's own
/// fields. The examples are in tests/fixtures/tax/&lt;state&gt;/&lt;year&gt;/examples.json and how a guide's words map to the
/// certificate, with the examples whose printed arithmetic is off, in tests/fixtures/tax/examples.json.
/// </summary>
public sealed class StateWorkedExampleTests
{
    private static readonly string _folder = Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax");
    private static readonly JsonObject _maps = JsonNode.Parse(File.ReadAllText(Path.Combine(_folder, "examples.json")))!.AsObject();

    public static TheoryData<string, string, int> Examples()
    {
        var data = new TheoryData<string, string, int>();

        foreach (var (jurisdiction, _) in _maps)
        {
            foreach (var year in new[] { "2026", "2027" })
            {
                var examples = Read(jurisdiction, year);

                for (var index = 0; index < examples.Count; index++)
                {
                    // An example of a step only (a prorated amount, a credit) has no wages of a pay to work out.
                    if (Wage(examples[index]!) is not null && examples[index]!["period"] is not null && examples[index]!["expected"] is not null)
                    {
                        data.Add(jurisdiction, year, index);
                    }
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public async Task AGuidesExample_IsWhatTheEngineCalculates(string jurisdiction, string year, int index)
    {
        // Arrange
        var map = _maps[jurisdiction]!;
        var example = Read(jurisdiction, year)[index]!;
        var known = map["known"]?[$"{year}/{index}"];

        if (known?["skip"] is not null)
        {
            Assert.Skip(known["skip"]!.GetValue<string>());
        }

        var state = string.Join('-', jurisdiction.Split('-').Take(2));
        var shipped = ShippedTaxRules.Read($"{state.ToLowerInvariant()}-{year}");
        var wage = Wage(example)!.Value;
        var periods = Periods(example["period"]!.GetValue<string>());
        var values = Certificate(map, example);

        // A guide's federal tax is a given figure of the example.
        var federal = example["federalTaxWithheld"]?.GetValue<decimal>() ?? example["annualFederalTaxWithheld"]?.GetValue<decimal>() / periods;

        if (federal is not null)
        {
            shipped.Rules.Add(new IncomeTaxRule { ItemId = "federal", Name = "Federal tax of the example", TaxCode = "US-FIT", Jurisdiction = "US", Category = IncomeTaxCategories.IncomeTax, Payer = IncomeTaxPayer.Employee, Method = "Percentage", Rate = federal.Value / wage * 100m, Enabled = true });
        }

        // Social Security and Medicare, for a state that deducts them.
        if (example["federalTaxes"] is not null)
        {
            shipped.Rules.AddRange(ShippedTaxRules.Read($"united-states-{year}").Rules.Where(rule => rule.TaxCode is "US-SS-EE" or "US-MED-EE"));
        }

        var places = new List<string> { "US", state };

        if (jurisdiction != state)
        {
            places.Add(jurisdiction);
        }

        // A state's certificate may add to a federal form its tax reads.
        List<IncomeTaxElection> elections = values.Remove("@", out var reads)
            ? [new() { Jurisdiction = reads, Values = values }, new() { Jurisdiction = state, Values = values.Where(value => value.Key == "ExtraWithholding").ToDictionary() }]
            : [new() { Jurisdiction = state, Values = values }];

        // The federal form a state's tax reads, beside the state's own certificate.
        if (example["federalForm"] is JsonObject form)
        {
            elections.Add(new() { Jurisdiction = "US", Values = form.ToDictionary(field => field.Key, field => field.Value!.GetValue<string>(), StringComparer.Ordinal) });
        }

        var lives = example["certificate"]?["YonkersResident"]?.GetValue<bool>() == false ? places.Take(2).ToList() : places;
        var bonus = Money(example["supplemental"]);
        var pay = new Dictionary<string, decimal>(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = wage, [IncomeTaxCategories.SocialInsurance] = wage };

        // Act
        var result = await shipped.Provider().CalculateAsync(new IncomeTaxRequest
        {
            RegisteredJurisdictions = ["US", state],
            HomeJurisdictions = lives,
            WorkJurisdictions = places,
            Elections = elections,
            PayDate = DateOnly.Parse(example["date"]?.GetValue<string>() ?? map["dates"]?[year]?.GetValue<string>() ?? $"{year}-06-15", CultureInfo.InvariantCulture),
            PeriodsPerYear = periods,
            Income = bonus is null ? pay : [],
            SupplementalIncome = bonus is null ? [] : new Dictionary<string, decimal>(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = bonus.Value, [IncomeTaxCategories.SocialInsurance] = bonus.Value },
            RegularIncomePerPeriod = pay,
            Currency = "USD",
        }, TestContext.Current.CancellationToken);

        // Assert
        var codes = map["codes"]?.AsArray().Select(code => code!.GetValue<string>()).ToHashSet() ?? [$"{jurisdiction}-SIT"];

        Assert.DoesNotContain(result.Problems, problem => codes.Contains(problem.TaxCode));

        // Some guides round to whole dollars in an example, others print the cents.
        var expected = known?["calculated"]?.GetValue<decimal>() ?? example["formula"]?.GetValue<decimal>() ?? example["expected"]!.GetValue<decimal>();
        var amount = result.Lines.Where(line => codes.Contains(line.TaxCode)).Sum(line => Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero));

        Assert.True(expected == amount, $"{example["text"]} (page {example["page"]}): printed {example["expected"]}, calculated {amount}");
    }

    private static Dictionary<string, string> Certificate(JsonNode map, JsonNode example)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (name, value) in map["certificate"]?.AsObject() ?? [])
        {
            values[name] = value!.GetValue<string>();
        }

        if (map["table"]?.GetValue<string>() is { } column && example["table"]?.GetValue<string>() is { } table)
        {
            values[column] = map["values"]![table]!.GetValue<string>();
        }

        foreach (var (name, value) in example["certificate"]?.AsObject() ?? [])
        {
            var text = value!.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();
            var fields = map["fields"]?[name]?.GetValue<string>() ?? name;

            foreach (var field in fields.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                values[field] = map["values"]?[text]?.GetValue<string>() ?? text;
            }
        }

        return values;
    }

    private static decimal? Money(JsonNode node)
        => node is not null && node.GetValueKind() == JsonValueKind.Number ? node.GetValue<decimal>() : null;

    private static decimal? Wage(JsonNode example)
        => Money(example["wages"]) ?? (Money(example["annualWages"]) is { } year && example["period"] is not null ? year / Periods(example["period"]!.GetValue<string>()) : null);

    private static int Periods(string period)
        => period switch
        {
            "daily" => 260,
            "weekly" => 52,
            "biweekly" => 26,
            "semimonthly" => 24,
            "monthly" => 12,
            "quarterly" => 4,
            "semiannual" => 2,
            "annual" => 1,
            _ => throw new InvalidOperationException($"The pay period {period} is not known."),
        };

    private static JsonArray Read(string jurisdiction, string year)
    {
        var path = Path.Combine(_folder, jurisdiction, year, "examples.json");

        if (!File.Exists(path))
        {
            return [];
        }

        var file = JsonNode.Parse(File.ReadAllText(path))!;

        return file is JsonArray array ? array : file["examples"]?.AsArray() ?? [];
    }
}
