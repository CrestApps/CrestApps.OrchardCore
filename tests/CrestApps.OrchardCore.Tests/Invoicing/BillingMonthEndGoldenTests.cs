using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Billing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Projects.Billing;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// WP13-T03 against the golden fixture <c>tests/fixtures/psa/billing/month-end/</c> (WP13-T00, never edited here): the
/// December month-end of 3 accounts, 5 agreements, 400 time entries and 20 expenses. The billable items are made from
/// the input by the fixture's rules 1 to 3 (time through the posting calculator of time approval), all approved; billing
/// review then posts them with the cut-off day of 28 December, grouped by each account's policy (Agreements Billing's
/// per agreement, Projects Billing's per project, or the combined default). The drafts must be the fixture's 7 expected
/// invoices, line for line, with no item posted twice and the 47 later items left waiting.
/// </summary>
public sealed class BillingMonthEndGoldenTests
{
    private static readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Fact]
    public async Task Golden_MonthEnd_PostsTheExpectedInvoices()
    {
        // Arrange
        var input = Case("input.json")["input"].AsObject();
        var expected = Case("expected-invoices.json")["expected"]["invoices"].AsArray();
        var summary = Case("expected-summary.json")["expected"].AsObject();
        var policies = input["accounts"].AsArray().ToDictionary(account => (string)account["id"], account => PolicyName((string)account["groupingPolicy"]), StringComparer.Ordinal);
        var items = BillableItems(input).ToList();

        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services =>
        {
            services.AddInvoiceGroupingPolicy<AgreementInvoiceGroupingPolicy>();
            services.AddInvoiceGroupingPolicy<ProjectInvoiceGroupingPolicy>();
            services.AddSingleton<IPartyBillingProfileService>(new FixtureProfiles(policies));
        });

        var sources = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var chunk in items.Chunk(50))
        {
            await harness.InScopeAsync(async services =>
            {
                var manager = services.GetRequiredService<IBillableItemManager>();

                foreach (var (source, item) in chunk)
                {
                    await manager.CreateAsync(item, TestContext.Current.CancellationToken);
                    sources[item.ItemId] = source;
                }

                return true;
            });
        }

        // Act
        var result = await harness.InScopeAsync(services => services.GetRequiredService<IBillingReviewService>().PostAsync(new BillingPostRequest
        {
            CutOffDate = DateOnly.Parse((string)input["cutOffDate"], CultureInfo.InvariantCulture),
        }, TestContext.Current.CancellationToken));

        var actual = new List<(string BillTo, string Currency, string Group, decimal Subtotal, List<string> Lines)>();

        foreach (var posted in result.Invoices)
        {
            var invoice = await harness.FindInvoiceAsync(posted.InvoiceId);

            actual.Add((
                posted.Party.Id,
                posted.Currency,
                GroupValue(posted.GroupKey),
                invoice.Totals.Subtotal,
                [.. invoice.Lines.Select(line => Line(sources[line.SourceId], line.Quantity, line.UnitPrice, Math.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero))).Order(StringComparer.Ordinal)]));
        }

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal((int)summary["billableItems"], items.Count);
        Assert.Equal((int)summary["posted"], result.PostedItemIds.Count);
        Assert.Equal((int)summary["posted"], result.PostedItemIds.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            summary["deferredSources"].AsArray().Select(value => (string)value).Order(StringComparer.Ordinal),
            items.Where(pair => !result.PostedItemIds.Contains(pair.Item.ItemId)).Select(pair => pair.Source).Order(StringComparer.Ordinal));
        Assert.Equal((int)summary["invoices"], result.Invoices.Count);

        foreach (var invoice in expected)
        {
            var billTo = (string)invoice["billTo"];
            var group = invoice["group"].AsObject();
            var groupValue = (string)(group["agreement"] ?? group["project"]);
            var match = actual.Where(candidate => candidate.BillTo == billTo && candidate.Currency == (string)invoice["currency"] && candidate.Group == groupValue).ToList();

            Assert.True(match.Count == 1, $"The invoice of {billTo} for {groupValue ?? "(none)"} was posted {match.Count} times.");

            var lines = invoice["lines"].AsArray()
                .Select(line => Line((string)line["source"], decimal.Parse((string)line["quantity"], CultureInfo.InvariantCulture), decimal.Parse((string)line["unitPrice"], CultureInfo.InvariantCulture), decimal.Parse((string)line["amount"], CultureInfo.InvariantCulture)))
                .Order(StringComparer.Ordinal)
                .ToList();

            Assert.Equal(lines, match[0].Lines);
            Assert.Equal((int)invoice["lineCount"], match[0].Lines.Count);
            Assert.Equal(decimal.Parse((string)invoice["subtotal"], CultureInfo.InvariantCulture), match[0].Subtotal);
        }

        foreach (var (currency, total) in summary["postedTotalsByCurrency"].AsObject())
        {
            Assert.Equal(decimal.Parse((string)total, CultureInfo.InvariantCulture), actual.Where(invoice => invoice.Currency == currency).Sum(invoice => invoice.Subtotal));
        }
    }

    // The billable items of the run, by the fixture's rules 1 to 3, each with its source key.
    private static IEnumerable<(string Source, BillableItem Item)> BillableItems(JsonObject input)
    {
        var agreements = input["agreements"].AsArray().ToDictionary(agreement => (string)agreement["id"], agreement => agreement.AsObject(), StringComparer.Ordinal);
        var periodStart = DateOnly.Parse((string)input["period"]["start"], CultureInfo.InvariantCulture);
        var entries = input["timeEntries"].AsArray().Select(entry => entry.AsObject()).ToList();

        // Rule 2: entries charged to a fixed-price agreement give nothing; the rest are counted per agreement in start
        // order through time approval's posting calculator.
        var postable = entries
            .Where(entry => (string)entry["chargedTo"] is not { } chargedTo || (string)agreements[chargedTo]["kind"] != "FixedPrice")
            .Select(entry => new TimePostingEntry(
                (string)entry["id"],
                DateTime.Parse((string)entry["start"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                (int)entry["minutes"],
                (bool)entry["stageBillable"],
                (string)entry["chargedTo"] is { } agreementId ? "Agreement:" + agreementId : null,
                false,
                decimal.Parse((string)entry["billRate"]["amount"], CultureInfo.InvariantCulture)))
            .ToList();
        var coverage = new Dictionary<string, TimeChargeCoverage>(StringComparer.Ordinal);

        foreach (var (id, agreement) in agreements)
        {
            var key = "Agreement:" + id;
            var charged = postable.Where(entry => entry.ChargedTo == key).ToList();

            coverage[key] = (string)agreement["entitlement"]?["kind"] switch
            {
                "Hours" => new TimeChargeCoverage
                {
                    Kind = TimeCoverageKind.Hours,
                    CoveredMinutes = TimeEntryPostingCalculator.SplitBalance(charged, (int)agreement["entitlement"]["amount"] - (int)agreement["usedBeforeRunMinutes"], 0),
                },
                "Money" => new TimeChargeCoverage
                {
                    Kind = TimeCoverageKind.Hours,
                    CoveredMinutes = SplitMoney(charged, decimal.Parse((string)agreement["entitlement"]["amount"], CultureInfo.InvariantCulture) - decimal.Parse((string)agreement["usedBeforeRunAmount"], CultureInfo.InvariantCulture)),
                },
                _ => new TimeChargeCoverage { Kind = TimeCoverageKind.None },
            };
        }

        var calculation = TimeEntryPostingCalculator.Calculate(postable, coverage);

        Assert.Null(calculation.Error);

        foreach (var (entryId, minutes, _) in calculation.Items)
        {
            var entry = entries.Single(candidate => (string)candidate["id"] == entryId);
            var start = DateTime.Parse((string)entry["start"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

            yield return ("TimeEntry:" + entryId, Item(
                (string)entry["account"],
                (string)entry["billRate"]["currency"],
                DocumentLineKind.Time,
                DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(start, _zone)),
                minutes / 60m,
                decimal.Parse((string)entry["billRate"]["amount"], CultureInfo.InvariantCulture),
                0m,
                (string)entry["chargedTo"],
                (string)entry["project"]));
        }

        // Rule 3: additions, billable milestones and billable expenses.
        foreach (var (id, agreement) in agreements)
        {
            foreach (var addition in agreement["additions"]?.AsArray() ?? [])
            {
                yield return ($"Addition:{id}/{(string)addition["id"]}/{periodStart:yyyy-MM}", Item(
                    (string)agreement["account"],
                    (string)agreement["currency"],
                    DocumentLineKind.Recurring,
                    periodStart,
                    decimal.Parse((string)addition["quantity"], CultureInfo.InvariantCulture),
                    decimal.Parse((string)addition["unitPrice"], CultureInfo.InvariantCulture),
                    0m,
                    id,
                    (string)agreement["project"]));
            }

            foreach (var milestone in agreement["milestones"]?.AsArray().Where(candidate => (string)candidate["status"] == "Billable") ?? [])
            {
                yield return ($"Milestone:{id}/{(string)milestone["id"]}", Item(
                    (string)agreement["account"],
                    (string)agreement["currency"],
                    DocumentLineKind.Service,
                    DateOnly.Parse((string)milestone["achieved"], CultureInfo.InvariantCulture),
                    1m,
                    decimal.Parse((string)milestone["amount"], CultureInfo.InvariantCulture),
                    0m,
                    id,
                    (string)agreement["project"]));
            }
        }

        foreach (var expense in input["expenses"].AsArray())
        {
            var chargedTo = (string)expense["chargedTo"];
            var agreement = chargedTo is null ? null : agreements[chargedTo];

            if (!(bool)expense["billable"] || (string)agreement?["kind"] == "FixedPrice")
            {
                continue;
            }

            yield return ("Expense:" + (string)expense["id"], Item(
                (string)expense["account"],
                (string)expense["cost"]["currency"],
                DocumentLineKind.Expense,
                DateOnly.Parse((string)expense["date"], CultureInfo.InvariantCulture),
                1m,
                decimal.Parse((string)expense["cost"]["amount"], CultureInfo.InvariantCulture),
                agreement is null ? 0m : decimal.Parse((string)agreement["expenseMarkupPercent"], CultureInfo.InvariantCulture),
                chargedTo,
                (string)expense["project"]));
        }
    }

    // ME2: a money entitlement covers what its remaining amount buys at each entry's rate, in start order.
    private static Dictionary<string, int> SplitMoney(IEnumerable<TimePostingEntry> entries, decimal left)
    {
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in entries.Where(entry => entry.StageBillable).OrderBy(entry => entry.StartUtc).ThenBy(entry => entry.Id, StringComparer.Ordinal))
        {
            var take = left <= 0m ? 0 : (int)Math.Min(entry.Minutes, Math.Floor(left * 60m / entry.BillRate));

            covered[entry.Id] = take;
            left -= take * entry.BillRate / 60m;
        }

        return covered;
    }

    private static BillableItem Item(string account, string currency, DocumentLineKind kind, DateOnly date, decimal quantity, decimal unitCost, decimal markup, string agreementId, string projectId)
        => new()
        {
            ItemId = Guid.NewGuid().ToString("n")[..26],
            Party = new PartyRef(PartyKinds.Account, account),
            PartyName = account,
            Kind = kind,
            Date = date,
            Description = $"{kind} {date:yyyy-MM-dd}",
            Quantity = quantity,
            UnitCost = unitCost,
            MarkupPercent = markup,
            Currency = currency,
            AgreementId = agreementId,
            ProjectId = projectId,
            ReviewState = BillableReviewState.Approved,
        };

    private static string Line(string source, decimal quantity, decimal unitPrice, decimal amount)
        => string.Create(CultureInfo.InvariantCulture, $"{source} {quantity:0.00} x {unitPrice:0.00} = {amount:0.00}");

    private static string GroupValue(string key)
        => key is null ? null : key[(key.IndexOf(':', StringComparison.Ordinal) + 1)..];

    private static string PolicyName(string fixturePolicy)
        => fixturePolicy switch
        {
            "PerAgreement" => "Agreement",
            "PerProject" => "Project",
            _ => "Combined",
        };

    private static JsonObject Case(string file)
        => JsonNode.Parse(File.ReadAllText(Path.Combine(FixtureFolder(), file)))["cases"].AsArray().Single().AsObject();

    private static string FixtureFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "billing", "month-end");

            if (Directory.Exists(path))
            {
                return path;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("tests/fixtures/psa/billing/month-end was not found above the test output folder.");
    }

    // The accounts' grouping policies, as Accounts and the account's Invoicing card would give them.
    private sealed class FixtureProfiles(IReadOnlyDictionary<string, string> policies) : IPartyBillingProfileService
    {
        public Task<PartyBillingProfile> GetAsync(PartyRef party, CancellationToken cancellationToken = default)
            => Task.FromResult(new PartyBillingProfile
            {
                Party = party,
                InvoiceGroupingPolicy = policies.GetValueOrDefault(party.Id),
                Contact = new CrestApps.OrchardCore.Addresses.Models.ContactInfo { Name = party.Id },
            });
    }
}
