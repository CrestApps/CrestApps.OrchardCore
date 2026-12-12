using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// WP08-T04 against the golden fixture <c>tests/fixtures/psa/time/approval-posting.json</c> (WP08-T00, never edited
/// here). Every single-approval case runs through the posting rules; every case one person's time can hold (no two
/// entries at once, no invalid minutes) runs again through the real submit, approve and posting services; every sequence
/// (approve, recall, edit, add, invoice, repost) runs through the real services, step by step.
/// </summary>
public sealed class TimeApprovalPostingGoldenTests
{
    public static TheoryData<string> SingleCases
        => [.. Cases().Where(item => item["input"]?["actions"] is null).Select(item => (string)item["id"])];

    public static TheoryData<string> ServiceCases
        => [.. Cases().Where(item => item["input"]?["actions"] is null && item["expected"]?["error"] is null && !Overlaps(item)).Select(item => (string)item["id"])];

    public static TheoryData<string> SequenceCases
        => [.. Cases().Where(item => item["input"]?["actions"] is not null).Select(item => (string)item["id"])];

    [Theory]
    [MemberData(nameof(SingleCases))]
    public void Golden_PostingRules(string caseId)
    {
        // Arrange
        var item = Case(caseId);
        var input = item["input"].AsObject();
        var entries = Entries(input).ToList();
        var coverage = new Dictionary<string, TimeChargeCoverage>(StringComparer.Ordinal);

        foreach (var (id, kind, balance, rounding) in Agreements(input, entries))
        {
            coverage["Agreement:" + id] = new TimeChargeCoverage
            {
                Kind = kind,
                RoundingMinutes = rounding,
                CoveredMinutes = TimeEntryPostingCalculator.SplitBalance(entries.Where(entry => entry.ChargedTo == "Agreement:" + id), balance, rounding),
            };
        }

        // Act
        var result = TimeEntryPostingCalculator.Calculate(entries, coverage);

        // Assert
        var expected = item["expected"].AsObject();

        if (expected["error"] is { } error)
        {
            Assert.Equal((string)error, result.Error);

            return;
        }

        Assert.Null(result.Error);
        Assert.Equal(ExpectedItems(expected), [.. result.Items.Select(posted => (posted.EntryId, posted.Minutes, posted.Amount))]);
        Assert.Equal(ExpectedSnapshots(expected), [.. result.Snapshots]);
    }

    [Theory]
    [MemberData(nameof(ServiceCases))]
    public async Task Golden_ApprovalPostsThroughTheServices(string caseId)
    {
        // Arrange
        var item = Case(caseId);
        await using var kit = await KitAsync(item);
        var date = await AddEntriesAsync(kit, item["input"].AsObject());

        // Act
        var submitted = await kit.SubmitAsync(date);
        var approved = await kit.ApproveAsync(submitted.Approval.ItemId);

        // Assert
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal(TimeApprovalStatus.Posted, (await kit.FindAsync(submitted.Approval.PeriodStart)).Status);
        await AssertStateAsync(kit, item["expected"].AsObject());
    }

    [Theory]
    [MemberData(nameof(SequenceCases))]
    public async Task Golden_Sequences(string caseId)
    {
        // Arrange
        var item = Case(caseId);
        await using var kit = await KitAsync(item);
        var input = item["input"].AsObject();
        var date = await AddEntriesAsync(kit, input);
        var actions = input["actions"].AsArray();
        var steps = item["expected"]["steps"].AsArray();

        Assert.Equal(actions.Count, steps.Count);

        for (var index = 0; index < actions.Count; index++)
        {
            var action = actions[index].AsObject();
            var step = steps[index].AsObject();

            // Act
            var error = await RunAsync(kit, action, date);

            // Assert
            Assert.Equal((string)action["action"], (string)step["action"]);

            if (step["error"] is { } expectedError)
            {
                Assert.True((string)expectedError == error, $"Step {index + 1} ({action["action"]}) of {caseId}: expected {expectedError}, got {error ?? "success"}.");

                continue;
            }

            Assert.True(error is null, $"Step {index + 1} ({action["action"]}) of {caseId} was refused: {error}.");
            await AssertStateAsync(kit, step);
        }
    }

    // Runs an action of a sequence; returns the fixture's code of a refusal, or null.
    private static async Task<string> RunAsync(TimeApprovalKit kit, JsonObject action, DateOnly date)
    {
        var periodStart = new DateOnly(date.Year, date.Month, date.Day).AddDays(-(((int)date.DayOfWeek + 6) % 7));

        switch ((string)action["action"])
        {
            case "approve":
                if (action["rate"] is { } rate)
                {
                    kit.Rate = Money(rate);
                }

                var submitted = await kit.SubmitAsync(date);

                if (!submitted.Succeeded)
                {
                    return submitted.Code;
                }

                var approved = await kit.ApproveAsync(submitted.Approval.ItemId);

                return approved.Succeeded ? null : approved.Code;

            case "recall":
                // A period never submitted has no approval: it is open, so there is nothing to recall.
                if (await kit.FindAsync(periodStart) is not { } approval)
                {
                    return TimeApprovalErrors.NotApproved;
                }

                var recalled = await kit.RecallAsync(approval.ItemId);

                return recalled.Succeeded ? null : recalled.Code;

            case "editEntry":
                var id = (string)action["entry"];
                var entry = await kit.EntryAsync(id);
                var edited = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync(id, entry.StageId, entry.StartUtc, entry.StartUtc.AddMinutes((int)action["minutes"]), entry.Note, "manager", "Correction."));

                return edited.Succeeded ? null : TimeApprovalErrors.EntryLocked;

            case "addEntry":
                var added = await AddAsync(kit, action["entry"].AsObject());

                return added.Succeeded ? null : TimeApprovalErrors.EntryLocked;

            case "invoice":
                await kit.Harness.RunAsync(async services =>
                {
                    var manager = services.GetRequiredService<IBillableItemManager>();

                    foreach (var billable in (await manager.GetAllAsync()).Where(candidate => candidate.SourceType == TimeTrackerConstants.EntryRecordKind && !candidate.IsBilled))
                    {
                        billable.InvoiceId = "inv-1";
                        billable.InvoiceLineId = "line-" + billable.SourceId;
                        await manager.UpdateAsync(billable);
                    }
                });

                return null;

            case "repost":
                var approvalToRepost = await kit.FindAsync(periodStart);
                var reposted = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeEntryPostingService>().PostAsync(approvalToRepost.ItemId));

                return reposted.Succeeded ? null : reposted.Code;

            default:
                throw new InvalidOperationException($"Unknown action {action["action"]}.");
        }
    }

    // The current billable items and rate snapshots against the fixture's, in entry start order.
    private static async Task AssertStateAsync(TimeApprovalKit kit, JsonObject expected)
    {
        var entries = (await kit.EntriesAsync()).OrderBy(entry => entry.StartUtc).ThenBy(entry => entry.ItemId, StringComparer.Ordinal).ToList();
        var order = entries.Select((entry, index) => (entry.ItemId, index)).ToDictionary(pair => pair.ItemId, pair => pair.index, StringComparer.Ordinal);
        var items = (await kit.ItemsAsync())
            .OrderBy(billable => order[billable.SourceId])
            .Select(billable => (billable.SourceId, (int)Math.Round(billable.Quantity * 60m), Math.Round(billable.Quantity * billable.UnitPrice, 2, MidpointRounding.AwayFromZero)))
            .ToList();
        var snapshots = new List<(string, decimal)>();

        foreach (var entry in entries)
        {
            if (entry.TryGet<RateSnapshot>(out var snapshot))
            {
                snapshots.Add((entry.ItemId, snapshot.BillRate));
            }
        }

        Assert.Equal(ExpectedItems(expected), items);
        Assert.Equal(ExpectedSnapshots(expected), snapshots);
    }

    private static async Task<TimeApprovalKit> KitAsync(JsonObject item)
    {
        var input = item["input"].AsObject();
        var kit = await TimeApprovalKit.CreateAsync((string)item["timeZone"] ?? "America/New_York");

        kit.Rate = Money(input["rate"]);
        kit.Currency = (string)input["rate"]["currency"];

        foreach (var (id, kind, balance, rounding) in Agreements(input, [.. Entries(input)]))
        {
            kit.Agreements[id] = (kind, balance, rounding);
        }

        return kit;
    }

    // Adds the case's entries; returns a local day of their period.
    private static async Task<DateOnly> AddEntriesAsync(TimeApprovalKit kit, JsonObject input)
    {
        var first = DateTime.MaxValue;

        foreach (var entry in input["entries"].AsArray().Select(node => node.AsObject()))
        {
            var added = await AddAsync(kit, entry);

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            var start = Start(entry);

            first = start < first ? start : first;
        }

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(first, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")));
    }

    private static Task<TimeTrackerResult> AddAsync(TimeApprovalKit kit, JsonObject entry)
    {
        if (entry["rate"] is { } rate)
        {
            kit.RatesByStart[Start(entry)] = Money(rate);
        }

        return kit.AddAsync((string)entry["id"], Start(entry), (int)entry["minutes"], (bool)entry["stageBillable"], (string)entry["chargedTo"], (string)entry["source"]);
    }

    private static IEnumerable<TimePostingEntry> Entries(JsonObject input)
    {
        var rate = Money(input["rate"]);

        foreach (var entry in input["entries"].AsArray().Select(node => node.AsObject()))
        {
            var chargedTo = (string)entry["chargedTo"];

            yield return new TimePostingEntry(
                (string)entry["id"],
                Start(entry),
                (int)entry["minutes"],
                (bool)entry["stageBillable"],
                chargedTo is null ? null : "Agreement:" + chargedTo,
                ((string)entry["source"])?.StartsWith("WorkOrder:", StringComparison.Ordinal) == true,
                entry["rate"] is { } own ? Money(own) : rate);
        }
    }

    // The agreements of a case; the worked example's shorthand is one Hours agreement per charged record.
    private static IEnumerable<(string Id, TimeCoverageKind Kind, int Balance, int Rounding)> Agreements(JsonObject input, IReadOnlyList<TimePostingEntry> entries)
    {
        if (input["balanceMinutesLeft"] is { } shorthand)
        {
            foreach (var chargedTo in entries.Select(entry => entry.ChargedTo).Where(id => id is not null).Distinct(StringComparer.Ordinal))
            {
                yield return (chargedTo["Agreement:".Length..], TimeCoverageKind.Hours, (int)shorthand, 0);
            }

            yield break;
        }

        foreach (var agreement in input["agreements"]?.AsArray().Select(node => node.AsObject()) ?? [])
        {
            var kind = (string)agreement["entitlementKind"] switch
            {
                "Hours" => TimeCoverageKind.Hours,
                "Unlimited" => TimeCoverageKind.Unlimited,
                _ => TimeCoverageKind.None,
            };

            yield return ((string)agreement["id"], kind, agreement["balanceMinutesLeft"] is { } left ? (int)left : 0, (int)agreement["roundingMinutes"]);
        }
    }

    private static List<(string, int, decimal)> ExpectedItems(JsonObject expected)
        => [.. expected["billableItems"].AsArray().Select(node => ((string)node["entry"], (int)node["minutes"], Money(node["amount"])))];

    private static List<(string, decimal)> ExpectedSnapshots(JsonObject expected)
        => [.. expected["rateSnapshots"].AsArray().Select(node => ((string)node["entry"], Money(node["billRate"])))];

    private static bool Overlaps(JsonObject item)
    {
        var spans = item["input"]["entries"].AsArray().Select(node => (Start: Start(node.AsObject()), End: Start(node.AsObject()).AddMinutes(Math.Max(0, (int)node["minutes"])))).OrderBy(span => span.Start).ToList();

        return spans.Zip(spans.Skip(1)).Any(pair => pair.Second.Start < pair.First.End);
    }

    private static DateTime Start(JsonObject entry)
        => DateTime.Parse((string)entry["start"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private static decimal Money(JsonNode money)
        => decimal.Parse((string)money["amount"], CultureInfo.InvariantCulture);

    private static JsonObject Case(string id)
        => Cases().Single(item => (string)item["id"] == id);

    private static IReadOnlyList<JsonObject> Cases()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "time", "approval-posting.json");

            if (File.Exists(path))
            {
                return [.. JsonNode.Parse(File.ReadAllText(path))["cases"].AsArray().Select(node => node.AsObject())];
            }
        }

        throw new FileNotFoundException("tests/fixtures/psa/time/approval-posting.json was not found above the test output folder.");
    }
}
