using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What failures with the same cause have in common, so that a night with forty of them gives one issue.
/// </summary>
internal static partial class FailureGroup
{
    // What only happens because time goes by says nothing about the cause.
    private static readonly string[] _background = ["ran", "ran-while-waiting", "log", "broken"];

    /// <summary>
    /// Gets the group of a failure: the rule, and the last three things that happened before it broke.
    /// </summary>
    /// <param name="broken">The rule.</param>
    /// <param name="trace">What happened.</param>
    /// <returns>The group.</returns>
    public static string Get(BrokenRule broken, SimulationTrace trace)
    {
        ArgumentNullException.ThrowIfNull(broken);
        ArgumentNullException.ThrowIfNull(trace);

        var before = trace.Entries
            .TakeWhile(entry => entry.Kind != "broken" || !entry.Details.StartsWith($"{broken.RuleId}:", StringComparison.Ordinal))
            .Where(entry => !_background.Contains(entry.Kind, StringComparer.Ordinal))
            .TakeLast(3)
            .Select(entry => entry.Kind);

        return $"{broken.RuleId} {Numbers().Replace(broken.Message.Split('\n')[0], "#")} after {string.Join(", ", before)}";
    }

    [GeneratedRegex(@"\+?\d[\d.:\-]*")]
    private static partial Regex Numbers();
}
