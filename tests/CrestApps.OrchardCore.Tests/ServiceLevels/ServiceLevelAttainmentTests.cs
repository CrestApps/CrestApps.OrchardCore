using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ServiceLevels.Models;
using NodaTime;

namespace CrestApps.OrchardCore.Tests.ServiceLevels;

/// <summary>
/// Service level attainment (WP04-T05): met ÷ completed per metric and priority of the timers completed in a period, read
/// against the golden KPI fixture's <c>sla-attainment</c> case (<c>tests/fixtures/psa/analytics/kpis.json</c>).
/// </summary>
public sealed class ServiceLevelAttainmentTests
{
    [Fact]
    public void Attainment_FromTimers_MatchesFixture()
    {
        // Arrange: the fixture's December data set and its sla-attainment case.
        var fixture = JsonNode.Parse(File.ReadAllText(FixturePath()))!.AsObject();
        var testCase = fixture["cases"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "sla-attainment")!;
        var input = testCase["input"]!;
        var zone = DateTimeZoneProviders.Tzdb[testCase["timeZone"]!.GetValue<string>()];
        var period = input["period"]!;
        var timers = fixture["dataSets"]![input["dataSet"]!.GetValue<string>()]!["tickets"]!.AsArray()
            .SelectMany(ticket => ticket!["timers"]!.AsArray()
                .Where(timer => timer!["completedUtc"] is JsonValue)
                .Select(timer => new ServiceLevelAttainmentTimer(
                    timer!["metric"]!.GetValue<string>(),
                    ticket["priority"]!.GetValue<string>(),
                    PolicyId: null,
                    timer["targetSeconds"]!.GetValue<long>(),
                    timer["elapsedSeconds"]!.GetValue<long>(),
                    DateTime.Parse(timer["completedUtc"]!.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal))))
            .ToList();

        // Act
        var groups = ServiceLevelAttainment.Compute(
            timers,
            DateOnly.Parse(period["start"]!.GetValue<string>(), CultureInfo.InvariantCulture),
            DateOnly.Parse(period["end"]!.GetValue<string>(), CultureInfo.InvariantCulture),
            zone);

        // Assert
        var expected = testCase["expected"]!["attainment"]!.AsArray().Select(row => (
            Metric: row!["metric"]!.GetValue<string>(),
            Priority: row["priority"]!.GetValue<string>(),
            Completed: row["completed"]!.GetValue<int>(),
            Met: row["met"]!.GetValue<int>(),
            Percent: decimal.Parse(row["percent"]!.GetValue<string>(), CultureInfo.InvariantCulture)));

        Assert.Equal(
            expected.OrderBy(row => row.Metric, StringComparer.Ordinal).ThenBy(row => row.Priority, StringComparer.Ordinal),
            groups.Select(group => (group.Metric, group.Priority, group.Completed, group.Met, group.Percent ?? -1m)));
    }

    [Fact]
    public void Attainment_EqualIsMet_AndNoneCompletedHasNoPercent()
    {
        // Act and assert
        Assert.True(ServiceLevelAttainment.IsMet(3600, 3600));
        Assert.False(ServiceLevelAttainment.IsMet(3601, 3600));
        Assert.Null(ServiceLevelAttainment.Percent(0, 0));
        Assert.Equal(66.67m, ServiceLevelAttainment.Percent(2, 3));
    }

    private static string FixturePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "tests", "fixtures", "psa")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? throw new DirectoryNotFoundException("The repository root wasn't found."), "tests", "fixtures", "psa", "analytics", "kpis.json");
    }
}
