using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// The capacity calculator against the golden fixture <c>tests/fixtures/psa/resource-planning/capacity.json</c>
/// (WP10-T00, written by an independent author and never edited here): shift patterns, contracts by the day and the
/// week, holidays, partial, whole-day and timed absences, time off, overnight shifts, three time zones across the US
/// and EU daylight-saving changes, demand spreading, utilization and the refused inputs. Every field a case states is
/// compared, and only those.
/// </summary>
public sealed class CapacityGoldenTests
{
    private const string DateFormat = "yyyy-MM-dd";

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();

        foreach (var item in Load())
        {
            data.Add((string)item["id"]);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Capacity_MatchesTheGoldenCase(string id)
    {
        // Arrange
        var item = Load().Single(candidate => (string)candidate["id"] == id);
        var zone = (string)item["timeZone"];
        var input = (JsonObject)item["input"];
        var expected = (JsonObject)item["expected"];
        var (from, to) = View(input);
        var (capacity, demands, kinds) = Read(input, zone);

        // Act
        var result = CapacityCalculator.Calculate(capacity, from, to, demands, kinds);

        // Assert
        if (expected["error"] is JsonValue error)
        {
            Assert.Equal((string)error, result.Error);

            return;
        }

        Assert.Null(result.Error);
        Assert.Equal((int)expected["capacityMinutes"], result.CapacityMinutes);

        if (expected["days"] is JsonArray days)
        {
            Assert.Equal(
                days.Select(day => ((string)day["date"], (int)day["capacityMinutes"])),
                result.Cells.Select(cell => (Text(cell.Date), cell.CapacityMinutes)));
        }

        if (expected["cells"] is JsonArray cells)
        {
            Assert.Equal(
                cells.Select(cell => ((string)cell["date"], (int)cell["capacityMinutes"], (int)cell["demandMinutes"])),
                result.Cells.Select(cell => (Text(cell.Date), cell.CapacityMinutes, cell.DemandMinutes)));
        }

        if (expected["demandMinutes"] is JsonValue demand)
        {
            Assert.Equal((int)demand, result.DemandMinutes);
        }

        if (expected["overallocatedDates"] is JsonArray overallocated)
        {
            Assert.Equal(overallocated.Select(date => (string)date), result.OverallocatedDates.Select(Text));
        }

        if (expected.ContainsKey("utilizationPercent"))
        {
            Assert.Equal((string)expected["utilizationPercent"], result.UtilizationPercent?.ToString("0.00", CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void Fixture_HasEveryCaseTheReadmeLists()
    {
        // Arrange and act
        var ids = Load().Select(item => (string)item["id"]).ToList();

        // Assert: 33 capacity cases, 10 demand and utilization cases and 10 refused inputs.
        Assert.Equal(53, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    private static (DateOnly From, DateOnly To) View(JsonObject input)
    {
        if (input["week"] is JsonValue week)
        {
            var monday = Date((string)week);

            return (monday, monday.AddDays(6));
        }

        return (Date((string)input["range"]["start"]), Date((string)input["range"]["end"]));
    }

    private static (CapacityInput Input, List<CapacityDemand> Demands, AllocationKind[] Kinds) Read(JsonObject input, string zone)
    {
        var capacity = new CapacityInput
        {
            TimeZoneId = zone,
            ContractMinutesPerDay = (int?)input["contractMinutesPerDay"],
            ContractMinutesPerWeek = (int?)input["contractMinutesPerWeek"],
            WorkDays = [.. Days(input["workDays"])],
            Holidays = [.. ((input["holidays"] as JsonArray) ?? []).Select(date => Date((string)date))],
        };

        foreach (var shift in ((input["shifts"] as JsonArray) ?? []).OfType<JsonObject>())
        {
            var start = TimeOnly.ParseExact((string)shift["start"], "HH:mm", CultureInfo.InvariantCulture);
            var end = TimeOnly.ParseExact((string)shift["end"], "HH:mm", CultureInfo.InvariantCulture);
            var breakMinutes = (int?)shift["breakMinutes"] ?? 0;

            if (shift["date"] is JsonValue date)
            {
                capacity.Shifts.Add(CapacityShift.Local(Date((string)date), start, end, breakMinutes));
            }
            else
            {
                capacity.ShiftPatterns.Add(new CapacityShiftPattern { Days = [.. Days(shift["days"])], Start = start, End = end, BreakMinutes = breakMinutes });
            }
        }

        foreach (var absence in ((input["absences"] as JsonArray) ?? []).OfType<JsonObject>())
        {
            capacity.Absences.Add(absence["start"] is JsonValue start
                ? new CapacityAbsence { StartUtc = Utc((string)start, zone), EndUtc = Utc((string)absence["end"], zone) }
                : new CapacityAbsence { Date = Date((string)absence["date"]), Minutes = (int?)absence["minutes"] });
        }

        foreach (var range in ((input["timeOff"] as JsonArray) ?? []).OfType<JsonObject>())
        {
            capacity.TimeOff.Add(new CapacityDateRange(Date((string)range["start"]), Date((string)range["end"])));
        }

        var demands = ((input["allocations"] as JsonArray) ?? []).OfType<JsonObject>().Select(allocation => new CapacityDemand
        {
            Id = (string)allocation["id"],
            Kind = Enum.Parse<AllocationKind>((string)allocation["kind"]),
            Start = Date((string)allocation["start"]),
            End = Date((string)allocation["end"]),
            MinutesPerDay = (int?)allocation["minutesPerDay"],
            TotalMinutes = (int?)allocation["totalMinutes"],
            Released = (string)allocation["status"] == "Released",
        }).ToList();

        var kinds = input["demandKinds"] is JsonArray wanted ? wanted.Select(kind => Enum.Parse<AllocationKind>((string)kind)).ToArray() : null;

        return (capacity, demands, kinds);
    }

    private static IEnumerable<DayOfWeek> Days(JsonNode days)
        => ((days as JsonArray) ?? []).Select(day => (string)day switch
        {
            "Mon" => DayOfWeek.Monday,
            "Tue" => DayOfWeek.Tuesday,
            "Wed" => DayOfWeek.Wednesday,
            "Thu" => DayOfWeek.Thursday,
            "Fri" => DayOfWeek.Friday,
            "Sat" => DayOfWeek.Saturday,
            "Sun" => DayOfWeek.Sunday,
            _ => throw new InvalidOperationException($"Unknown day {day}."),
        });

    // A local YYYY-MM-DDTHH:mm in the person's zone, resolved as the calculator resolves wall times.
    private static DateTime Utc(string local, string zone)
        => CalendarTime.ToUtc(DateTime.ParseExact(local, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), zone);

    private static DateOnly Date(string text)
        => DateOnly.ParseExact(text, DateFormat, CultureInfo.InvariantCulture);

    private static string Text(DateOnly date)
        => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static List<JsonObject> Load()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "resource-planning", "capacity.json");

            if (File.Exists(path))
            {
                return [.. (JsonNode.Parse(File.ReadAllText(path))!["cases"] as JsonArray)!.OfType<JsonObject>()];
            }
        }

        throw new FileNotFoundException("tests/fixtures/psa/resource-planning/capacity.json was not found above the test output folder.");
    }
}
