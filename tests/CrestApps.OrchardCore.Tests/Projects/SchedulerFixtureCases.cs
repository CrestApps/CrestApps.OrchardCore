using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Reads the golden scheduler networks of <c>tests/fixtures/psa/projects/networks/</c> (WP09-T00, never edited here) and
/// compares a schedule with a case's expected values: every field the case states, and only those.
/// </summary>
internal static class SchedulerFixtureCases
{
    private const string LocalFormat = "yyyy-MM-dd'T'HH:mm";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Gets the folder of the networks, found above the test output folder.
    /// </summary>
    public static string Folder()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "projects", "networks");

            if (Directory.Exists(path))
            {
                return path;
            }
        }

        throw new DirectoryNotFoundException("tests/fixtures/psa/projects/networks was not found above the test output folder.");
    }

    /// <summary>
    /// Lists every case as (file, case id).
    /// </summary>
    public static IEnumerable<(string File, string Id)> All()
    {
        foreach (var file in Directory.GetFiles(Folder(), "*.json").OrderBy(name => name, StringComparer.Ordinal))
        {
            foreach (var item in (JsonNode.Parse(File.ReadAllText(file))!["cases"] as JsonArray)!)
            {
                yield return (Path.GetFileName(file), (string)item!["id"]);
            }
        }
    }

    /// <summary>
    /// Loads a case.
    /// </summary>
    public static JsonObject Load(string file, string id)
        => (JsonNode.Parse(File.ReadAllText(Path.Combine(Folder(), file)))!["cases"] as JsonArray)!
            .OfType<JsonObject>()
            .Single(item => (string)item["id"] == id);

    /// <summary>
    /// Builds the network of a case on its calendar: Monday to Friday, 09:00 to 17:00, with its holidays.
    /// </summary>
    public static ScheduleNetwork Network(JsonObject item)
    {
        var input = (JsonObject)item["input"]!;
        var calendar = HoursSchedule.OfficeWeek((string)item["timeZone"]);

        foreach (var holiday in (input["holidays"] as JsonArray) ?? [])
        {
            calendar.DateExceptions.Add(new HoursDateException { Date = DateOnly.ParseExact((string)holiday!, DateFormat, CultureInfo.InvariantCulture), Closed = true });
        }

        return new ScheduleNetwork
        {
            ProjectStart = DateOnly.ParseExact((string)input["projectStart"]!, DateFormat, CultureInfo.InvariantCulture),
            Calendar = calendar,
            Phases = [.. ((input["phases"] as JsonArray) ?? []).Select(phase => new SchedulePhase((string)phase!["id"], (string)phase["parent"]))],
            Tasks = [.. ((JsonArray)input["tasks"]!).Select(task => new ScheduleTask
            {
                Id = (string)task!["id"],
                Minutes = (int)task["minutes"]!,
                PhaseId = (string)task["phase"],
                PinnedStartLocal = task["pinnedStart"] is { } pin ? DateTime.ParseExact((string)pin!, LocalFormat, CultureInfo.InvariantCulture) : null,
                DependsOn = [.. ((task["dependsOn"] as JsonArray) ?? []).Select(link => new ScheduleLink(
                    (string)link!["task"],
                    TypeOf((string)link["type"]),
                    (int?)link["lagMinutes"] ?? 0))],
            })],
        };
    }

    /// <summary>
    /// Compares a schedule with a case's expected values.
    /// </summary>
    /// <returns>The differences, empty when they agree.</returns>
    public static List<string> Compare(JsonObject item, ScheduleResult result)
    {
        var expected = (JsonObject)item["expected"]!;
        var differences = new List<string>();

        if (expected["error"] is { } error)
        {
            if (result.Error != (string)error)
            {
                differences.Add($"error: expected {error}, got {result.Error ?? "a schedule"}");
            }

            return differences;
        }

        if (!result.Succeeded)
        {
            differences.Add($"refused with {result.Error} at {result.ErrorTaskId}");

            return differences;
        }

        if (expected["projectFinishLocal"] is { } finish && Local(result.ProjectFinishLocal) != (string)finish)
        {
            differences.Add($"projectFinishLocal: expected {finish}, got {Local(result.ProjectFinishLocal)}");
        }

        var byId = result.Tasks.ToDictionary(task => task.Id, StringComparer.Ordinal);

        foreach (var row in ((expected["tasks"] as JsonArray) ?? []).OfType<JsonObject>())
        {
            var id = (string)row["id"];

            if (!byId.TryGetValue(id, out var task))
            {
                differences.Add($"{id}: missing");

                continue;
            }

            Check(differences, id, row, "start", Date(task.StartLocal));
            Check(differences, id, row, "finish", Date(task.FinishLocal));
            Check(differences, id, row, "startLocal", Local(task.StartLocal));
            Check(differences, id, row, "finishLocal", Local(task.FinishLocal));
            Check(differences, id, row, "totalSlackMinutes", task.TotalSlackMinutes.ToString(CultureInfo.InvariantCulture));
            Check(differences, id, row, "critical", task.Critical ? "true" : "false");
            Check(differences, id, row, "pinConflict", task.PinConflict ? "true" : "false");
        }

        var phases = result.Phases.ToDictionary(phase => phase.Id, StringComparer.Ordinal);

        foreach (var row in ((expected["phases"] as JsonArray) ?? []).OfType<JsonObject>())
        {
            var id = (string)row["id"];

            if (!phases.TryGetValue(id, out var phase))
            {
                differences.Add($"phase {id}: missing");

                continue;
            }

            Check(differences, "phase " + id, row, "start", phase.StartLocal is { } start ? Date(start) : null);
            Check(differences, "phase " + id, row, "finish", phase.FinishLocal is { } end ? Date(end) : null);
            Check(differences, "phase " + id, row, "startLocal", phase.StartLocal is { } startLocal ? Local(startLocal) : null);
            Check(differences, "phase " + id, row, "finishLocal", phase.FinishLocal is { } finishLocal ? Local(finishLocal) : null);
            Check(differences, "phase " + id, row, "effortMinutes", phase.EffortMinutes.ToString(CultureInfo.InvariantCulture));
        }

        return differences;
    }

    // An unknown type maps to a value no link type has, which the scheduler refuses.
    private static ProjectDependencyType TypeOf(string type)
        => type switch
        {
            null or "FS" => ProjectDependencyType.FinishToStart,
            "SS" => ProjectDependencyType.StartToStart,
            "FF" => ProjectDependencyType.FinishToFinish,
            "SF" => ProjectDependencyType.StartToFinish,
            _ => (ProjectDependencyType)(-1),
        };

    private static void Check(List<string> differences, string id, JsonObject row, string field, string actual)
    {
        if (!row.ContainsKey(field))
        {
            return;
        }

        var node = row[field];
        var expected = node is null ? null : node.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.True => "true",
            System.Text.Json.JsonValueKind.False => "false",
            _ => node.ToString(),
        };

        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            differences.Add($"{id}.{field}: expected {expected ?? "null"}, got {actual ?? "null"}");
        }
    }

    private static string Local(DateTime value)
        => value.ToString(LocalFormat, CultureInfo.InvariantCulture);

    private static string Date(DateTime value)
        => value.ToString(DateFormat, CultureInfo.InvariantCulture);
}
