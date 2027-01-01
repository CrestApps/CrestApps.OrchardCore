using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// Every amount the agencies print in their withholding tables, worked out by the engine with the shipped rules. The
/// cells are in tests/fixtures/tax/&lt;jurisdiction&gt;/&lt;year&gt;/cells.csv and how each agency made its tables (which wage
/// of a row it used and how it rounded) in tests/fixtures/tax/cells.json. The differences a table has with its own
/// formula are counted there too, with the reason, so that a new one fails.
/// </summary>
public sealed class TaxTableCellTests
{
    private const string OutputVariable = "TAX_TABLE_CELLS_OUTPUT";

    // "2/4" runs the second quarter of the tables, so four processes can share them.
    private const string PartVariable = "TAX_TABLE_CELLS_PART";

    private static readonly string _folder = Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax");
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };
    private static readonly Dictionary<string, Convention> _conventions = JsonSerializer.Deserialize<Dictionary<string, Convention>>(File.ReadAllText(Path.Combine(_folder, "cells.json")), _options);

    public static TheoryData<string, string> Editions()
    {
        var editions = new TheoryData<string, string>();
        var part = Environment.GetEnvironmentVariable(PartVariable)?.Split('/').Select(int.Parse).ToArray() ?? [1, 1];
        var index = 0;

        foreach (var jurisdiction in _conventions.Keys)
        {
            foreach (var path in Directory.GetFiles(Path.Combine(_folder, jurisdiction), "cells.csv", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var year = Path.GetFileName(Path.GetDirectoryName(path));

                // A year on file for reading only, such as a proposed table or an old edition, has no shipped rule.
                if (year is ("2026" or "2027") && index++ % part[1] == part[0] - 1)
                {
                    editions.Add(jurisdiction, year);
                }
            }
        }

        return editions;
    }

    [Theory]
    [MemberData(nameof(Editions))]
    public async Task EveryPrintedAmount_IsWhatTheEngineCalculates(string jurisdiction, string year)
    {
        // Arrange
        var convention = _conventions[jurisdiction];
        var state = string.Join('-', jurisdiction.Split('-').Take(2)).ToLowerInvariant();
        var recipes = new List<string> { state == "us" ? $"united-states-{year}" : $"{state}-{year}" };
        var shipped = ShippedTaxRules.Read([.. recipes]);

        var cells = Read(Path.Combine(_folder, jurisdiction, year, "cells.csv")).Where(cell => convention.Skip is null || !cell.Status.StartsWith(convention.Skip, StringComparison.Ordinal)).ToList();

        if (convention.Federal is not null)
        {
            FederalTaxOfTheTables.Add(shipped, convention.Federal);
        }

        if (convention.DeductsFederal)
        {
            var federal = ShippedTaxRules.Read($"united-states-{year}");

            shipped.Rules.AddRange(federal.Rules.Where(rule => rule.TaxCode == "US-FIT"));
            shipped.Tables.AddRange(federal.Tables);
        }

        if (convention.DeductsSocialInsurance)
        {
            shipped.Rules.AddRange(ShippedTaxRules.Read($"united-states-{year}").Rules.Where(rule => rule.TaxCode is "US-SS-EE" or "US-MED-EE"));
        }

        if (convention.StatusIsLocalRate)
        {
            foreach (var status in cells.Select(cell => cell.Status).Distinct().Where(status => status.All(char.IsDigit)))
            {
                shipped.Rules.Single(rule => rule.TaxCode == $"{jurisdiction}-SIT").Parameters[$"LocalRate.{status}"] = Number(status) / 100m;
            }
        }

        foreach (var (name, value) in convention.Parameters ?? [])
        {
            // An amount of one year's tables only has the year in front: 2026/AddedTax.
            var key = name.StartsWith("20", StringComparison.Ordinal) ? name[5..] : name;

            if (key != name && !name.StartsWith(year, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var rule in shipped.Rules.Where(rule => rule.TaxCode == (convention.Code ?? $"{jurisdiction}-SIT")))
            {
                rule.Tables.Remove(key);
                rule.Parameters[key] = value;
            }
        }

        var differences = new ConcurrentBag<(decimal Size, string Text)>();
        var checkedCells = 0;

        // Act
        await Parallel.ForEachAsync(cells.Chunk(Math.Max(200, cells.Count / (Environment.ProcessorCount * 2))), TestContext.Current.CancellationToken, async (chunk, cancellationToken) =>
        {
            var provider = shipped.Provider();

            foreach (var cell in chunk)
            {
                if (WageOf(convention, cell) is not { } wage)
                {
                    continue;
                }

                var request = Request(convention, jurisdiction, year, cell, wage);
                var result = await provider.CalculateAsync(request, cancellationToken);
                var code = cell.Status.StartsWith("Nonresident", StringComparison.Ordinal) ? convention.NonresidentCode : convention.Code ?? $"{jurisdiction}-SIT";

                Assert.DoesNotContain(result.Problems, problem => problem.TaxCode == code);

                var calculated = result.Lines.Where(line => line.TaxCode == code).Sum(line => line.Amount);
                var amount = Printed(convention, cell.Period, calculated);

                Interlocked.Increment(ref checkedCells);

                if (amount != cell.Amount)
                {
                    differences.Add((Math.Abs(amount - cell.Amount), FormattableString.Invariant($"page {cell.Page}, {cell.Period}, {cell.Status}, {cell.From} to {cell.To}, {cell.Allowances}: printed {cell.Amount}, calculated {amount} ({calculated:0.0000}) on {wage}")));
                }
            }
        });

        // Assert
        var largest = differences.Select(difference => difference.Size).DefaultIfEmpty(0m).Max();
        var list = differences.Select(difference => difference.Text).Order(StringComparer.Ordinal).ToList();

        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } output)
        {
            await File.WriteAllLinesAsync(Path.Combine(output, $"{jurisdiction}-{year}.txt"), [$"{checkedCells} of {cells.Count} checked, {list.Count} differ by at most {largest}", .. list], TestContext.Current.CancellationToken);
        }

        var known = convention.Differences?.GetValueOrDefault(year) ?? new KnownDifferences();

        Assert.True(checkedCells > 0);
        Assert.True(list.Count == known.Cells && largest <= known.Most, FormattableString.Invariant($"{list.Count} of {checkedCells} cells differ by at most {largest}; {known.Cells} by at most {known.Most} are known:\n") + string.Join('\n', list.Take(20)));
        Assert.True(known.Cells == 0 || !string.IsNullOrWhiteSpace(known.Why), $"Say why {jurisdiction} {year} differs from its formula.");
    }

    private static IncomeTaxRequest Request(Convention convention, string jurisdiction, string year, Cell cell, decimal wage)
    {
        var parts = jurisdiction.Split('-');
        var state = string.Join('-', parts.Take(2));
        var places = parts.Length == 1 ? new List<string> { "US" } : ["US", state, .. parts.Length > 2 ? new[] { jurisdiction } : []];
        var nonresident = cell.Status.StartsWith("Nonresident", StringComparison.Ordinal);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var status = convention.Statuses?.GetValueOrDefault(cell.Status) ?? cell.Status switch { "single" => "Single", "married" => "Married", _ => cell.Status };

        foreach (var (name, value) in convention.Certificate ?? [])
        {
            values[name] = value;
        }

        if (cell.Allowances.Length > 0 && convention.Field is { Length: > 0 } field)
        {
            values[field] = convention.Values?.GetValueOrDefault(cell.Allowances) ?? cell.Allowances;
        }

        var elections = new List<IncomeTaxElection> { new() { Jurisdiction = parts.Length == 1 ? "US" : state, Values = values } };

        if (parts.Length == 1 || convention.ReadsFederalForm)
        {
            elections[0].Jurisdiction = "US";
            values["FormYear"] = status.EndsWith(".2019", StringComparison.Ordinal) ? "2019" : "2020";
            values["MultipleJobs"] = status.EndsWith(".Step2", StringComparison.Ordinal) ? "true" : "false";
            values["FilingStatus"] = status.Split('.')[0] == "Married" ? "MarriedFilingJointly" : status.Split('.')[0];
        }
        else if (convention.StatusIsLocalRate && status.All(char.IsDigit))
        {
            values["LocalCode"] = status;
        }
        else if (status is not "all" and not "All")
        {
            values[convention.StatusField ?? "FilingStatus"] = status;
        }

        // A city's certificate line is its own field of the state's certificate.
        if (parts.Length > 2 && values.Remove("Allowances", out var allowances))
        {
            values["Allowances"] = allowances;
            values[$"Allowances:{jurisdiction}"] = allowances;
        }

        if (convention.Federal is not null)
        {
            elections.Add(new IncomeTaxElection { Jurisdiction = "US", Values = new(StringComparer.Ordinal) { ["FormYear"] = "2020", ["FilingStatus"] = convention.FederalStatuses?.GetValueOrDefault(cell.Status) ?? "Single" } });
        }

        if (convention.DeductsFederal)
        {
            elections.Add(new IncomeTaxElection { Jurisdiction = "US", Values = new(StringComparer.Ordinal) { ["FormYear"] = "2019", ["FilingStatus"] = convention.FederalStatuses?.GetValueOrDefault(cell.Status) ?? "Single", ["Allowances"] = cell.Allowances } });
        }

        return new IncomeTaxRequest
        {
            RegisteredJurisdictions = convention.Federal is not null || convention.DeductsFederal || convention.DeductsSocialInsurance || parts.Length == 1 ? ["US", state] : [state],
            HomeJurisdictions = nonresident ? ["US", state] : places,
            WorkJurisdictions = places,
            Elections = elections,
            PayDate = DateOnly.Parse($"{year}-{convention.Dates?.GetValueOrDefault(year) ?? "06-15"}", CultureInfo.InvariantCulture),
            PeriodsPerYear = PeriodsOf(convention, cell.Period),
            Income = new Dictionary<string, decimal>(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = wage, [IncomeTaxCategories.SocialInsurance] = wage },
            Currency = "USD",
        };
    }

    private static int PeriodsOf(Convention convention, string period)
        => period switch
        {
            "daily" => convention.Daily ?? 260,
            "weekly" => 52,
            "biweekly" => 26,
            "semimonthly" => 24,
            "monthly" => 12,
            "quarterly" => 4,
            "semiannual" => 2,
            "annual" => 1,
            _ => throw new InvalidOperationException($"The pay period {period} is not known."),
        };

    // The wage of a row the agency worked the amount out on; null for a row the table leaves open.
    private static decimal? WageOf(Convention convention, Cell cell)
    {
        if (cell.To is not { } to)
        {
            return null;
        }

        var wage = convention.Wage switch
        {
            "upper" => to,
            "middleOfRoundLimits" => (Math.Floor(cell.From) + Math.Ceiling(to)) / 2m,
            _ => (cell.From + to) / 2m,
        };

        return convention.WageRound is { } step ? Math.Round(wage / step, MidpointRounding.ToEven) * step : wage;
    }

    private static decimal Printed(Convention convention, string period, decimal amount)
    {
        if (convention.Small is { } small && amount < small.Below)
        {
            return Math.Ceiling(amount / small.UpTo) * small.UpTo;
        }

        var step = convention.Rounds?.GetValueOrDefault(period) is { } own && own > 0 ? own : convention.Round;
        var steps = amount / step;

        if (amount < convention.BlankBelow)
        {
            return 0m;
        }

        return (convention.Up ? Math.Ceiling(steps) : convention.Down ? Math.Floor(steps) : Math.Round(steps, convention.HalfEven ? MidpointRounding.ToEven : MidpointRounding.AwayFromZero)) * step;
    }

    private static IEnumerable<Cell> Read(string path)
    {
        string[] header = null;

        foreach (var line in File.ReadLines(path))
        {
            var row = line.Split(',');

            if (row[0].StartsWith('#'))
            {
                header = row;

                continue;
            }

            for (var column = 3; column < row.Length; column++)
            {
                if (row[column].Length > 0)
                {
                    yield return new Cell(row[0], header[0][1..], header[1], Number(row[1]), row[2].Length == 0 ? null : Number(row[2]), header[column - 1], Number(row[column]));
                }
            }
        }
    }

    private static decimal Number(string text)
        => decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);

    private readonly record struct Cell(string Page, string Period, string Status, decimal From, decimal? To, string Allowances, decimal Amount);

    private sealed class Convention
    {
        public string Code { get; set; }

        public string NonresidentCode { get; set; }

        // Which wage of a row: its middle, its upper limit, or the middle of its limits in whole dollars.
        public string Wage { get; set; }

        // What an amount is printed to, when not cents.
        public decimal Round { get; set; } = 0.01m;

        // The same for the tables of one pay period.
        public Dictionary<string, decimal> Rounds { get; set; }

        // Amounts under a limit, printed up to the next step of their own.
        public SmallAmounts Small { get; set; }

        // An amount the table leaves out for being too small.
        public decimal BlankBelow { get; set; }

        public bool Up { get; set; }

        public bool Down { get; set; }

        public bool HalfEven { get; set; }

        // The days in a year of the daily table.
        public int? Daily { get; set; }

        // The certificate's field of the table's columns, and of its status.
        public string Field { get; set; } = "Allowances";

        // What every certificate of the tables says besides.
        public Dictionary<string, string> Certificate { get; set; }

        public string StatusField { get; set; }

        public Dictionary<string, string> Statuses { get; set; }

        public Dictionary<string, string> Values { get; set; }

        public bool ReadsFederalForm { get; set; }

        // Social Security and Medicare are taken off the wages first.
        public bool DeductsSocialInsurance { get; set; }

        // The amounts of the rule the tables leave out or have their own of, such as a step the guide says comes first.
        public Dictionary<string, decimal> Parameters { get; set; }

        // The year of the federal tax the table deducts, and the federal status of each of its columns.
        public string Federal { get; set; }

        public Dictionary<string, string> FederalStatuses { get; set; }

        // A day the edition was in use, by year (month and day).
        public Dictionary<string, string> Dates { get; set; }

        // The year a federal tax of the shipped rules is deducted, for tables made for a Form W-4 of 2019 or earlier.
        public bool DeductsFederal { get; set; }

        // What a wage is rounded to before the tax is worked out.
        public decimal? WageRound { get; set; }

        // The tables that aren't the shipped formula, by the start of their status, with the reason in "notes".
        public string Skip { get; set; }

        // Tables whose status is a local rate in hundredths of a percent.
        public bool StatusIsLocalRate { get; set; }

        public string Notes { get; set; }

        // The cells known to differ, by year, by how much at most, and why.
        public Dictionary<string, KnownDifferences> Differences { get; set; }
    }

    private sealed class SmallAmounts
    {
        public decimal Below { get; set; }

        public decimal UpTo { get; set; }
    }

    private sealed class KnownDifferences
    {
        public int Cells { get; set; }

        public decimal Most { get; set; }

        public string Why { get; set; }
    }
}
