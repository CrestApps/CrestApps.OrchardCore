using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Testing.Simulation.Reports;

/// <summary>
/// Turns what every part of a night found into one report for each cause.
/// </summary>
public static class SimulationTriage
{
    /// <summary>
    /// Gets one report for each cause, with the smallest example.
    /// </summary>
    /// <param name="summaries">What each part of the night found.</param>
    /// <param name="runUrl">Where to read more, if anywhere.</param>
    /// <returns>The reports, those with the most failures first.</returns>
    public static IReadOnlyList<SimulationFailureGroup> GetGroups(IEnumerable<SimulationSummary> summaries, string runUrl = null)
    {
        ArgumentNullException.ThrowIfNull(summaries);

        return
        [
            .. summaries
                .SelectMany(summary => summary.Failures.Select(failure => (Failure: failure, summary.Commit)))
                .GroupBy(item => item.Failure.Group, StringComparer.Ordinal)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => CreateGroup(group.Key, [.. group.Select(item => item.Failure)], group.First().Commit, runUrl)),
        ];
    }

    /// <summary>
    /// Describes a whole night in a few lines. Nothing in it is private.
    /// </summary>
    /// <param name="summaries">What each part of the night found.</param>
    /// <returns>The text, in Markdown.</returns>
    public static string Describe(IReadOnlyCollection<SimulationSummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);

        var text = new StringBuilder()
            .AppendLine("| What | Scenarios | Count | Events | Seconds, all parts | Each second and part | Failures | For every 10,000 |")
            .AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");

        foreach (var kind in summaries.GroupBy(summary => summary.Kind, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var count = kind.Sum(summary => summary.Count);
            var seconds = kind.Sum(summary => summary.Seconds);
            var failures = kind.Sum(summary => summary.Failures.Count + summary.PrivateFailures);

            text.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"| {kind.Key} | {kind.Sum(summary => summary.Runs)} | {count} | {kind.Sum(summary => summary.Events)} | {seconds:0} | {(seconds > 0 ? count / seconds : 0):0.0} | {failures} | {(count > 0 ? failures * 10_000d / count : 0):0.00} |"));
        }

        var hidden = summaries.Sum(summary => summary.PrivateFailures);

        if (hidden > 0)
        {
            text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"{hidden} of the failures are reported to the maintainers only.");
        }

        return text.ToString();
    }

    private static SimulationFailureGroup CreateGroup(string group, SimulationFailure[] failures, string commit, string runUrl)
    {
        var first = failures.FirstOrDefault(failure => failure.File is not null) ?? failures[0];
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(group)))[..10];
        var what = first.Message.Split('\n')[0];

        if (what.Length > 120)
        {
            what = what[..117] + "...";
        }

        var body = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"The simulation breaks **{first.RuleId}** in {failures.Length} {(failures.Length == 1 ? "run" : "runs")} with the same cause.")
            .AppendLine()
            .AppendLine("```text")
            .AppendLine(first.Message)
            .AppendLine("```")
            .AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"- Cause: `{group}`")
            .AppendLine(CultureInfo.InvariantCulture, $"- Seed: `{first.Seed}`");

        if (commit is not null)
        {
            body.AppendLine(CultureInfo.InvariantCulture, $"- Commit: {commit}");
        }

        if (first.File is not null)
        {
            body.AppendLine(CultureInfo.InvariantCulture, $"- Failure file: `{Path.GetFileName(first.File)}`{(runUrl is null ? null : $", in the files of [the run]({runUrl})")}. Run it again with `replay {Path.GetFileName(first.File)}`.");
        }

        body.AppendLine()
            .AppendLine("How to work with a failure file: `docs/engineering/testing/simulation-kit.md`. When it is fixed, keep the file as a fixture.");

        return new SimulationFailureGroup(key, $"Simulation: {first.RuleId}, {what} ({key})", body.ToString(), failures.Any(failure => failure.IsPrivate));
    }
}
