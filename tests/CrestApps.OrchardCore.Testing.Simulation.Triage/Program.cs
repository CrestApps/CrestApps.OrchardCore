using System.Text.Json;
using CrestApps.OrchardCore.Testing.Simulation.Reports;

// <folder with the results> <folder for the reports> [address of the run]
if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Use: <folder with the results> <folder for the reports> [address of the run]");

    return 2;
}

var json = new JsonSerializerOptions { WriteIndented = true };
var summaries = new List<SimulationSummary>();

foreach (var pattern in new[] { "results*.json", "private*.json" })
{
    foreach (var path in Directory.EnumerateFiles(args[0], pattern, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        summaries.Add(JsonSerializer.Deserialize<SimulationSummary>(File.ReadAllText(path), json));
    }
}

// A private file repeats the totals of the file it was split from, and adds only its failures.
var totals = summaries.Where(summary => !summary.IsPrivate).ToArray();

if (totals.Length == 0)
{
    Console.Error.WriteLine("No part left any results.");

    return 2;
}

var groups = SimulationTriage.GetGroups(summaries, args.Length == 3 ? args[2] : null);
var description = SimulationTriage.Describe(totals);

Directory.CreateDirectory(args[1]);
File.WriteAllText(Path.Combine(args[1], "summary.md"), description);
File.WriteAllText(Path.Combine(args[1], "issues.json"), JsonSerializer.Serialize(groups.Where(group => !group.IsPrivate), json));
File.WriteAllText(Path.Combine(args[1], "private.json"), JsonSerializer.Serialize(groups.Where(group => group.IsPrivate), json));
Console.WriteLine(description);

return totals.Any(summary => summary.Failures.Count + summary.PrivateFailures > 0) ? 1 : 0;
