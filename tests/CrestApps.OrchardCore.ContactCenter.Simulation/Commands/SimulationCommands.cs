using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The command line: <c>run</c>, <c>rules</c>, <c>replay</c> and <c>shrink</c>.
/// </summary>
internal static class SimulationCommands
{
    private static readonly DateTimeOffset _siteStart = new(2027, 2, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

    /// <summary>
    /// The commands, with what they take.
    /// </summary>
    public const string Help = """
        run     Runs random scenarios.   --runs 10 --calls 30 --agents 5 --workers 1 --seed v1:… --shard 1/4 --failures folder --results file.json --shrink yes --until I9 --times yes
        rules   Compares the calling rules with a second reading of the laws.   --contacts 1000000 --seed v1:… --results file.json
        replay  Runs the scenario of a failure file again.   replay file.json
        shrink  Makes the scenario of a failure file smaller.   shrink file.json --failures folder
        Anything else goes to the test runner.
        """;

    /// <summary>
    /// Returns whether a word is one of the commands.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsCommand(string word)
        => word is "run" or "rules" or "replay" or "shrink" or "help";

    /// <summary>
    /// Runs a command.
    /// </summary>
    /// <param name="arguments">What was typed.</param>
    /// <param name="output">Where to write.</param>
    /// <param name="cancellationToken">A token that stops it.</param>
    /// <returns>Zero when everything held.</returns>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, TextWriter output, CancellationToken cancellationToken)
    {
        var options = new CommandOptions([.. arguments.Skip(1)]);

        switch (arguments[0])
        {
            case "run":
                return await RunCallsAsync(options, output, cancellationToken);

            case "rules":
                return await CompareRulesAsync(options, output, cancellationToken);

            case "replay" when options.Words.Count == 1:
                return await ReplayAsync(options.Words[0], output, cancellationToken);

            case "shrink" when options.Words.Count == 1:
                return await ShrinkAsync(options, output, cancellationToken);

            default:
                await output.WriteLineAsync(Help);

                return arguments[0] == "help" ? 0 : 2;
        }
    }

    private static async Task<int> RunCallsAsync(CommandOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        var seed = options.GetSeed();
        var calls = options.GetNumber("calls", 30);
        var agents = options.GetNumber("agents", 5);
        var folder = options.GetText("failures");
        var shrinks = options.GetText("shrink", "no") is "yes" or "true";
        var until = options.GetText("until");
        var failures = new ConcurrentBag<RunFailure>();
        var waiting = new ConcurrentQueue<int>(GetShard(options.GetText("shard", "1/1"), options.GetNumber("runs", 10)));
        var runs = waiting.Count;
        long count = 0;
        long events = 0;
        var spent = new ConcurrentDictionary<string, (int Count, TimeSpan Time)>(StringComparer.Ordinal);

        await output.WriteLineAsync($"Seed {seed}: {runs} runs of {calls} calls and {agents} agents.");

        // Each worker has a site of its own. Starting them isn't part of the speed.
        var sites = new List<SimulatedSite>();

        try
        {
            for (var worker = 0; worker < options.GetNumber("workers", 1); worker++)
            {
                sites.Add(await SimulatedSite.StartAsync(_siteStart));
            }

            var started = Stopwatch.GetTimestamp();

            await Task.WhenAll(sites.Select(site => Task.Run(() => WorkAsync(site), cancellationToken)));

            var summary = new RunSummary
            {
                Kind = "calls",
                Seed = seed.ToString(),
                Runs = runs - waiting.Count,
                Count = count,
                Events = events,
                Seconds = Math.Round(Stopwatch.GetElapsedTime(started).TotalSeconds, 1),
                Failures = [.. failures.OrderBy(failure => failure.Group, StringComparer.Ordinal)],
            };

            await ReportAsync(summary, options, output, cancellationToken);

            if (options.GetText("times", "no") is "yes" or "true")
            {
                foreach (var (what, (times, time)) in spent.OrderByDescending(pair => pair.Value.Time))
                {
                    await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{time.TotalSeconds,8:0.0} s  {times,6} x {what}"));
                }
            }

            return failures.IsEmpty ? 0 : 1;
        }
        finally
        {
            foreach (var site in sites)
            {
                await site.DisposeAsync();
            }
        }

        async Task WorkAsync(SimulatedSite site)
        {
            while (waiting.TryDequeue(out var index))
            {
                var scenario = CallScenarioGenerator.Create(seed.Derive(index), calls, agents);

                var runner = CallScenarioCheck.CreateRunner(site, world =>
                {
                    Interlocked.Add(ref count, world.Carrier.Legs.Count(leg => leg.Kind is LegKind.Customer or LegKind.Caller));
                    Interlocked.Add(ref events, world.Events);

                    foreach (var (what, (times, time)) in world.Times)
                    {
                        spent.AddOrUpdate(what, (times, time), (_, known) => (known.Count + times, known.Time + time));
                    }
                }, until);

                var result = await runner.RunAsync(scenario, cancellationToken);

                if (result.BrokenRules.Count == 0)
                {
                    continue;
                }

                var broken = result.BrokenRules.FirstOrDefault(rule => rule.RuleId == until) ?? result.BrokenRules[0];
                var group = FailureGroup.Get(broken, result.Trace);
                string file = null;

                // The first of a group is made smaller. The others would only give the same again.
                if (folder is not null && !failures.Any(failure => failure.Group == group))
                {
                    file = await FailureWriter.WriteAsync(site, scenario, result, broken, folder, shrinks, cancellationToken);
                }

                failures.Add(new RunFailure(broken.RuleId, group, scenario.Seed, broken.Message, file));
                await output.WriteLineAsync($"{scenario.Seed} breaks {string.Join(", ", result.BrokenRules.Select(rule => rule.RuleId).Distinct())}: {broken.Message.Split('\n')[0]}{(file is null ? null : $" ({file})")}");

                if (broken.RuleId == until)
                {
                    waiting.Clear();
                }
            }
        }
    }

    private static async Task<int> CompareRulesAsync(CommandOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        var seed = options.GetSeed();
        var started = Stopwatch.GetTimestamp();
        var comparison = RuleComparison.Run(new GateReader(), seed, options.GetNumber("contacts", 1_000_000));

        await output.WriteLineAsync($"Seed {seed}: {comparison.AllowedCount} lawful and allowed, {comparison.StricterCount} stopped by a company's own settings.");

        var groups = comparison.Differences
            .GroupBy(difference => difference.Subject)
            .OrderByDescending(group => group.Count())
            .ToArray();

        foreach (var group in groups.Take(20))
        {
            await output.WriteLineAsync($"{group.Count()} x {group.First()}");
        }

        await ReportAsync(
            new RunSummary
            {
                Kind = "rules",
                Seed = seed.ToString(),
                Runs = 1,
                Count = comparison.Count,
                Seconds = Math.Round(Stopwatch.GetElapsedTime(started).TotalSeconds, 1),
                Failures = [.. groups.Select(group => new RunFailure("I2", $"I2 {group.Key}", seed.ToString(), group.First().ToString(), File: null))],
            },
            options,
            output,
            cancellationToken);

        return groups.Length == 0 ? 0 : 1;
    }

    private static async Task<int> ReplayAsync(string path, TextWriter output, CancellationToken cancellationToken)
    {
        await using var site = await SimulatedSite.StartAsync(_siteStart);
        var runner = CallScenarioCheck.CreateRunner(site);
        var file = await FailureFile<CallScenario>.ReadAsync(path, runner, cancellationToken);
        var result = await runner.RunAsync(file.Scenario, cancellationToken);

        foreach (var entry in result.Trace.Entries)
        {
            await output.WriteLineAsync(entry.ToString());
        }

        foreach (var broken in result.BrokenRules)
        {
            await output.WriteLineAsync($"{broken.RuleId}: {broken.Message}");
        }

        await output.WriteLineAsync(result.BrokenRules.Count == 0 ? $"Nothing breaks. It broke {file.RuleId} before." : "It still breaks.");

        return result.BrokenRules.Count == 0 ? 0 : 1;
    }

    private static async Task<int> ShrinkAsync(CommandOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        await using var site = await SimulatedSite.StartAsync(_siteStart);
        var runner = CallScenarioCheck.CreateRunner(site, ruleId: string.Empty);
        var file = await FailureFile<CallScenario>.ReadAsync(options.Words[0], runner, cancellationToken);
        var result = await runner.RunAsync(file.Scenario, cancellationToken);

        if (result.BrokenRules.FirstOrDefault(rule => rule.RuleId == file.RuleId) is not { } broken)
        {
            await output.WriteLineAsync($"The scenario doesn't break {file.RuleId} any more.");

            return 2;
        }

        var folder = options.GetText("failures", Path.GetDirectoryName(Path.GetFullPath(options.Words[0])));
        var path = await FailureWriter.WriteAsync(site, file.Scenario, result, broken, folder, shrinks: true, cancellationToken);
        await output.WriteLineAsync(path);

        return 0;
    }

    private static async Task ReportAsync(RunSummary summary, CommandOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"{summary.Count} {(summary.Kind == "rules" ? "contacts" : "calls")} in {summary.Seconds} s, {summary.PerSecond} a second. {summary.Failures.Count} failures in {summary.Failures.DistinctBy(failure => failure.Group).Count()} groups."));

        if (options.GetText("results") is { } path)
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
            }

            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(summary, _json) + "\n", cancellationToken);
        }
    }

    private static IEnumerable<int> GetShard(string shard, int runs)
    {
        var parts = shard.Split('/');
        var number = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var count = int.Parse(parts[1], CultureInfo.InvariantCulture);

        return Enumerable.Range(0, runs).Where(index => index % count == number - 1);
    }
}
