using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Projects.Billing;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Billing review against the golden fixture <c>tests/fixtures/psa/billing/month-end/</c> (never edited here): the
/// December month-end of 3 accounts, 5 agreements, 400 time entries and 20 expenses. The billable items are made from
/// the input by the fixture's rules 1 to 3 (time through time approval's agreement cover, which reads each agreement's
/// kind and its balances from the real balance service, and its posting calculator), all approved; billing
/// review then posts them with the cut-off day of 28 December, grouped by each account's policy (Agreement Billing's
/// per agreement, Projects Billing's per project, or the combined default). The drafts must be the fixture's expected
/// invoices, line for line, with no item posted twice and the later items left waiting.
/// <para>
/// One rule changed after the fixture was written: the time over an agreement's hours is billed by Agreement Billing, at
/// the agreement's own rate once the period closed, and no longer by posting the time. The fixture's lines for it are left
/// out here (<see cref="HoursOverage"/>), and the test asserts that posting makes none of them.
/// </para>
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
        var overage = HoursOverage(input);
        var deferred = summary["deferredSources"].AsArray().Select(value => (string)value).ToList();
        var lines = expected.SelectMany(invoice => invoice["lines"].AsArray()).Select(line => (string)line["source"]).ToList();
        var postedOverage = lines.Count(overage.Contains);

        Assert.NotEqual(0, postedOverage);
        Assert.DoesNotContain(items, pair => overage.Contains(pair.Source));
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal((int)summary["billableItems"] - postedOverage - deferred.Count(overage.Contains), items.Count);
        Assert.Equal((int)summary["posted"] - postedOverage, result.PostedItemIds.Count);
        Assert.Equal(result.PostedItemIds.Count, result.PostedItemIds.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            deferred.Where(source => !overage.Contains(source)).Order(StringComparer.Ordinal),
            items.Where(pair => !result.PostedItemIds.Contains(pair.Item.ItemId)).Select(pair => pair.Source).Order(StringComparer.Ordinal));
        Assert.Equal(expected.Count(invoice => invoice["lines"].AsArray().Any(line => !overage.Contains((string)line["source"]))), result.Invoices.Count);

        foreach (var invoice in expected)
        {
            var kept = invoice["lines"].AsArray().Where(line => !overage.Contains((string)line["source"])).ToList();

            if (kept.Count == 0)
            {
                continue;
            }

            var billTo = (string)invoice["billTo"];
            var group = invoice["group"].AsObject();
            var groupValue = (string)(group["agreement"] ?? group["project"]);
            var match = actual.Where(candidate => candidate.BillTo == billTo && candidate.Currency == (string)invoice["currency"] && candidate.Group == groupValue).ToList();

            Assert.True(match.Count == 1, $"The invoice of {billTo} for {groupValue ?? "(none)"} was posted {match.Count} times.");

            var expectedLines = kept
                .Select(line => Line((string)line["source"], decimal.Parse((string)line["quantity"], CultureInfo.InvariantCulture), decimal.Parse((string)line["unitPrice"], CultureInfo.InvariantCulture), decimal.Parse((string)line["amount"], CultureInfo.InvariantCulture)))
                .Order(StringComparer.Ordinal)
                .ToList();

            Assert.Equal(expectedLines, match[0].Lines);
            Assert.Equal(AmountOf(kept), match[0].Subtotal);
            Assert.Equal((int)invoice["lineCount"], invoice["lines"].AsArray().Count);
            Assert.Equal(decimal.Parse((string)invoice["subtotal"], CultureInfo.InvariantCulture), AmountOf(invoice["lines"].AsArray()));
        }

        foreach (var (currency, total) in summary["postedTotalsByCurrency"].AsObject())
        {
            var left = AmountOf(expected.Where(invoice => (string)invoice["currency"] == currency).SelectMany(invoice => invoice["lines"].AsArray()).Where(line => overage.Contains((string)line["source"])));

            Assert.Equal(decimal.Parse((string)total, CultureInfo.InvariantCulture) - left, actual.Where(invoice => invoice.Currency == currency).Sum(invoice => invoice.Subtotal));
        }
    }

    private static decimal AmountOf(IEnumerable<JsonNode> lines)
        => lines.Sum(line => decimal.Parse((string)line["amount"], CultureInfo.InvariantCulture));

    // The time charged to an agreement with hours: what the fixture bills of it is the time over those hours.
    private static HashSet<string> HoursOverage(JsonObject input)
    {
        var hours = input["agreements"].AsArray()
            .Where(agreement => (string)agreement["entitlement"]?["kind"] == "Hours")
            .Select(agreement => (string)agreement["id"])
            .ToHashSet(StringComparer.Ordinal);

        return input["timeEntries"].AsArray()
            .Where(entry => (string)entry["chargedTo"] is { } agreementId && hours.Contains(agreementId))
            .Select(entry => "TimeEntry:" + (string)entry["id"])
            .ToHashSet(StringComparer.Ordinal);
    }

    // The billable items of the run, by the fixture's rules 1 to 3, each with its source key.
    private static IEnumerable<(string Source, BillableItem Item)> BillableItems(JsonObject input)
    {
        var agreements = input["agreements"].AsArray().ToDictionary(agreement => (string)agreement["id"], agreement => agreement.AsObject(), StringComparer.Ordinal);
        var periodStart = DateOnly.Parse((string)input["period"]["start"], CultureInfo.InvariantCulture);
        var entries = input["timeEntries"].AsArray().Select(entry => entry.AsObject()).ToList();

        // Rule 2, through the product: time approval's agreement cover (AgreementTimeCoverageProvider) reads each
        // agreement's kind and its entitlement balances from the real balance service, and the posting calculator bills
        // the uncovered minutes. Only the usage the modules report (tickets and project tasks) is stood in for.
        var timeEntries = entries.Select(entry =>
        {
            var start = DateTime.Parse((string)entry["start"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            var timeEntry = new TimeEntry
            {
                ItemId = (string)entry["id"],
                UserId = (string)entry["staff"],
                StageId = (string)entry["stage"],
                StartUtc = start,
                EndUtc = start.AddMinutes((int)entry["minutes"]),
                SourceRef = (string)entry["subject"],
                ChargedTo = (string)entry["chargedTo"] is { } agreementId ? new RecordRef(AgreementsConstants.RecordKind, agreementId) : default,
            };

            timeEntry.Put(new RateSnapshot
            {
                BillRate = decimal.Parse((string)entry["billRate"]["amount"], CultureInfo.InvariantCulture),
                Currency = (string)entry["billRate"]["currency"],
            });

            return (Entry: timeEntry, Billable: (bool)entry["stageBillable"]);
        }).ToList();
        var models = agreements.ToDictionary(pair => pair.Key, pair => AgreementOf(pair.Value), StringComparer.Ordinal);
        var manager = new Mock<IAgreementManager>();
        manager.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => models.GetValueOrDefault(id));
        var balances = new AgreementBalanceService(
            null,
            new AgreementStore(null),
            [new FixtureUsage(agreements, timeEntries.Where(pair => pair.Billable).Select(pair => pair.Entry).ToList())],
            Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc)),
            NullLogger<AgreementBalanceService>.Instance);
        var provider = new AgreementTimeCoverageProvider(manager.Object, balances, []);
        var coverage = new Dictionary<string, TimeChargeCoverage>(StringComparer.Ordinal);

        // As posting does: the billable entries charged to each agreement.
        foreach (var group in timeEntries.Where(pair => pair.Billable && !pair.Entry.ChargedTo.IsEmpty).Select(pair => pair.Entry).GroupBy(entry => entry.ChargedTo.ToString(), StringComparer.Ordinal))
        {
            coverage[group.Key] = provider.GetCoverageAsync(group.First().ChargedTo, [.. group], TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        }

        var postable = timeEntries
            .Select(pair => new TimePostingEntry(
                pair.Entry.ItemId,
                pair.Entry.StartUtc,
                (int)(pair.Entry.EndUtc.Value - pair.Entry.StartUtc).TotalMinutes,
                pair.Billable,
                pair.Entry.ChargedTo.IsEmpty ? null : pair.Entry.ChargedTo.ToString(),
                false,
                pair.Entry.TryGet<RateSnapshot>(out var snapshot) ? snapshot.BillRate : 0m))
            .ToList();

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

    // An agreement of the fixture as Agreements stores it: its kind, term, time zone and entitlement.
    private static Agreement AgreementOf(JsonObject agreement)
    {
        var model = new Agreement
        {
            ItemId = (string)agreement["id"],
            AccountId = (string)agreement["account"],
            Name = (string)agreement["id"],
            Kind = (string)agreement["kind"],
            Currency = (string)agreement["currency"],
            StartDate = DateOnly.Parse((string)agreement["start"], CultureInfo.InvariantCulture),
            EndDate = (string)agreement["end"] is { } end ? DateOnly.Parse(end, CultureInfo.InvariantCulture) : null,
            TimeZoneId = _zone.Id,
        };

        if (agreement["entitlement"] is JsonObject entitlement)
        {
            model.Entitlements.Add(new AgreementEntitlement
            {
                Id = "ent-" + model.ItemId,
                Kind = (string)entitlement["kind"] == "Money" ? EntitlementKind.Money : EntitlementKind.Hours,
                Amount = (string)entitlement["kind"] == "Money"
                    ? decimal.Parse((string)entitlement["amount"], CultureInfo.InvariantCulture)
                    : (int)entitlement["amount"],
                Period = (string)entitlement["period"] == "Month" ? EntitlementPeriod.Month : EntitlementPeriod.Term,
            });
        }

        return model;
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

    // The usage the modules time is logged on report (tickets and project tasks count billable time against hours), and
    // the balance each agreement had used before the run, dated the day before December.
    private sealed class FixtureUsage(IReadOnlyDictionary<string, JsonObject> agreements, IReadOnlyList<TimeEntry> billable) : IAgreementUsageProvider
    {
        public string Name => "Fixture";

        public Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        {
            var source = agreements[agreement.ItemId];
            var usage = new List<AgreementUsage>();
            var before = new DateTime(2026, 11, 30, 17, 0, 0, DateTimeKind.Utc);

            if ((int?)source["usedBeforeRunMinutes"] is > 0 and var minutes)
            {
                usage.Add(new AgreementUsage { SourceRef = "before-run", StartUtc = before, Minutes = minutes });
            }

            if ((string)source["usedBeforeRunAmount"] is { } amount && decimal.Parse(amount, CultureInfo.InvariantCulture) > 0m)
            {
                usage.Add(new AgreementUsage { SourceRef = "before-run", StartUtc = before, Unit = AgreementUsageUnit.Money, Quantity = decimal.Parse(amount, CultureInfo.InvariantCulture), Currency = agreement.Currency });
            }

            usage.AddRange(billable
                .Where(entry => entry.ChargedTo.Id == agreement.ItemId)
                .Select(entry => new AgreementUsage
                {
                    SourceRef = entry.SourceRef,
                    UserId = entry.UserId,
                    StartUtc = entry.StartUtc,
                    Minutes = (entry.EndUtc.Value - entry.StartUtc).TotalMinutes,
                }));

            return Task.FromResult<IReadOnlyList<AgreementUsage>>([.. usage.Where(entry => entry.StartUtc >= fromUtc && entry.StartUtc < toUtc)]);
        }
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
