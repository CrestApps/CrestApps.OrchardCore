using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Records;
using NodaTime;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The coverage engine against the golden fixture <c>tests/fixtures/psa/agreements/coverage.json</c> (WP06-T00),
/// written and computed independently of this code: overlaps, exclusions, umbrella agreements, the account's default,
/// business-hours windows in several time zones, sites, entitlements and rate cards; and the budget of plan section 23.
/// </summary>
public sealed class AgreementCoverageGoldenTests
{
    public static TheoryData<string> CaseIds()
    {
        var data = new TheoryData<string>();

        foreach (var item in AgreementFixtures.LoadCases("coverage.json"))
        {
            data.Add(item["id"].GetValue<string>());
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Decide_MatchesTheGoldenCase(string id)
    {
        // Arrange
        var item = AgreementFixtures.LoadCases("coverage.json").Single(item => item["id"].GetValue<string>() == id);
        var (request, candidates, accountDefault, windows) = ToInput(item);
        var expected = item["expected"].AsObject();

        // Act
        var decision = AgreementCoverageEngine.Decide(request, candidates, accountDefault, windows, kind => kind == "TicketType");

        // Assert
        if (expected["error"] is { } error)
        {
            Assert.Equal(error.GetValue<string>(), decision.Error);

            return;
        }

        Assert.Null(decision.Error);
        Assert.Equal(
            (expected["agreement"]?.GetValue<string>(), expected["entitlement"]?.GetValue<string>(), expected["rateCard"]?.GetValue<string>(), expected["reason"].GetValue<string>()),
            (decision.AgreementId, decision.EntitlementId, decision.RateCardId, decision.Reason));
    }

    [Fact]
    public void GoldenFile_Has65Cases()
        => Assert.Equal(65, AgreementFixtures.LoadCases("coverage.json").Count);

    [Fact]
    public void Coverage_ResolvesWithinTheBudget()
    {
        // Arrange (plan section 23: 20 ms; an account with 50 agreements of 6 rules each, decided 1,000 times)
        var candidates = Enumerable.Range(0, 50).Select(index => new CoverageCandidate(
            new Agreement { ItemId = "a" + index, Number = "SA-" + index.ToString("D5", CultureInfo.InvariantCulture), AccountId = "acc", Status = AgreementStatus.Active, StartDate = new DateOnly(2026, 1, 1), Kind = index == 0 ? AgreementKinds.Umbrella : AgreementKinds.RecurringService },
            [.. Enumerable.Range(0, 6).Select(rule => new CoverageRule
            {
                Include = rule != 5,
                WorkRoleIds = rule % 2 == 0 ? ["role-" + rule] : [],
                TimeStageIds = rule % 3 == 0 ? ["stage-" + rule] : [],
                SubjectFilters = [new CoverageSubjectFilter { Kind = "Desk", Values = ["desk-" + (index % 7)] }],
            })])).ToList();
        var request = new CoverageRequest { AccountId = "acc", WorkDate = new DateOnly(2026, 12, 8), Subject = new RecordRef("Ticket", "t-1"), WorkRoleId = "role-2", SubjectValues = { ["Desk"] = "desk-3" } };
        AgreementCoverageEngine.Decide(request, candidates, null, null, null);

        // Act
        var watch = Stopwatch.StartNew();

        for (var run = 0; run < 1000; run++)
        {
            AgreementCoverageEngine.Decide(request, candidates, null, null, null);
        }

        watch.Stop();

        // Assert
        Assert.True(watch.Elapsed.TotalMilliseconds / 1000 < 20, $"One decision took {watch.Elapsed.TotalMilliseconds / 1000:0.###} ms.");
    }

    internal static (CoverageRequest Request, List<CoverageCandidate> Candidates, string AccountDefault, Dictionary<string, bool?> Windows) ToInput(JsonObject item)
    {
        var input = item["input"].AsObject();
        var zone = item["timeZone"].GetValue<string>();
        var account = input["account"]?.GetValue<string>();
        Assert.True(RecordRef.TryParse(input["subject"].GetValue<string>(), out var subject));

        var request = new CoverageRequest
        {
            AccountId = account,
            WorkDate = AgreementFixtures.Date(input["workDate"]),
            WorkStartUtc = AgreementFixtures.Instant(input["workStart"]),
            Subject = subject,
            WorkRoleId = input["workRole"]?.GetValue<string>(),
            TimeStageId = input["stage"]?.GetValue<string>(),
            SiteId = input["site"]?.GetValue<string>(),
        };

        foreach (var (field, kind) in new[] { ("desk", "Desk"), ("ticketType", "TicketType"), ("category", "Category") })
        {
            if (input[field] is { } value)
            {
                request.SubjectValues[kind] = value.GetValue<string>();
            }
        }

        var candidates = input["agreements"].AsArray().Select(node =>
        {
            var agreement = new Agreement
            {
                ItemId = node["id"].GetValue<string>(),
                Number = node["number"]?.GetValue<string>(),
                AccountId = node["account"]?.GetValue<string>() ?? account,
                Kind = node["kind"].GetValue<string>(),
                Status = (node["status"]?.GetValue<string>() ?? "Active") switch
                {
                    "Active" => AgreementStatus.Active,
                    "Draft" => AgreementStatus.Draft,
                    "Expired" => AgreementStatus.Expired,
                    "Cancelled" => AgreementStatus.Canceled,
                    _ => AgreementStatus.Paused,
                },
                StartDate = AgreementFixtures.Date(node["start"]).Value,
                EndDate = AgreementFixtures.Date(node["end"]),
                Entitlements = [.. (node["entitlements"]?.AsArray() ?? []).Select(entitlement => new AgreementEntitlement
                {
                    Id = entitlement["id"].GetValue<string>(),
                    Kind = Enum.Parse<EntitlementKind>(entitlement["kind"].GetValue<string>()),
                })],
            };

            return new CoverageCandidate(agreement, [.. node["rules"].AsArray().Select(rule => ToRule(rule.AsObject()))]);
        }).ToList();

        var windows = new Dictionary<string, bool?>(StringComparer.Ordinal);

        if (request.WorkStartUtc is { } start && input["schedules"] is JsonObject schedules)
        {
            foreach (var (scheduleId, schedule) in schedules)
            {
                windows[scheduleId] = IsInside(schedule.AsObject(), schedule["timeZone"]?.GetValue<string>() ?? zone, start);
            }
        }

        return (request, candidates, input["accountDefaultAgreement"]?.GetValue<string>(), windows);
    }

    private static CoverageRule ToRule(JsonObject node)
    {
        static List<string> List(JsonNode values)
            => [.. (values?.AsArray() ?? []).Select(value => value.GetValue<string>())];

        var rule = new CoverageRule
        {
            Include = node["include"].GetValue<bool>(),
            WorkRoleIds = List(node["workRoles"]),
            TimeStageIds = List(node["stages"]),
            SiteIds = List(node["sites"]),
            RateCardId = node["rateCard"]?.GetValue<string>(),
        };

        foreach (var (field, kind) in new[] { ("desks", "Desk"), ("ticketTypes", "TicketType"), ("categories", "Category"), ("subjectKinds", "RecordKind") })
        {
            if (List(node[field]) is { Count: > 0 } values)
            {
                rule.SubjectFilters.Add(new CoverageSubjectFilter { Kind = kind, Values = values });
            }
        }

        if (node["timeWindow"] is { } window)
        {
            rule.TimeWindow = new CoverageTimeWindow { HoursScheduleId = window["schedule"].GetValue<string>(), Inside = window["inside"].GetValue<bool>() };
        }

        return rule;
    }

    // The fixture's business hours: a holiday is outside all day; otherwise inside when the local time is in [start, end)
    // of an interval of the weekday.
    private static bool IsInside(JsonObject schedule, string timeZoneId, DateTime startUtc)
    {
        var local = Instant.FromDateTimeUtc(DateTime.SpecifyKind(startUtc, DateTimeKind.Utc)).InZone(DateTimeZoneProviders.Tzdb[timeZoneId]).LocalDateTime;
        var date = new DateOnly(local.Year, local.Month, local.Day);

        if ((schedule["holidays"]?.AsArray() ?? []).Any(holiday => AgreementFixtures.Date(holiday) == date))
        {
            return false;
        }

        var day = local.DayOfWeek.ToString()[..3];
        var time = new TimeOnly(local.Hour, local.Minute);

        return (schedule["days"]?[day]?.AsArray() ?? []).Any(interval => time >= TimeOnly.Parse(interval[0].GetValue<string>(), CultureInfo.InvariantCulture) && time < TimeOnly.Parse(interval[1].GetValue<string>(), CultureInfo.InvariantCulture));
    }
}
