using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Runs a solution that was written down as calls, without a model.
/// </summary>
/// <param name="site">The site. It is put back to its start before the run.</param>
public sealed partial class ScriptedRunner(OfficeSite site)
{
    /// <summary>
    /// Runs a solution of a task.
    /// </summary>
    /// <param name="task">The task.</param>
    /// <param name="solution">One of its solutions. A right one has to get by with the approvals of the task; a wrong one is allowed everything, so that the graders have something to find.</param>
    /// <returns>The run.</returns>
    public async Task<OfficeRun> RunAsync(OfficeTask task, TaskSolution solution)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(solution);

        await site.ResetAsync(task);

        using var stop = site.Recorder.Start(new RunCaps());
        var caller = new PersonaToolCaller(site, task.Persona);
        var script = new ApprovalScript(task.Approvals);
        var kept = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        var calls = new List<RecordedCall>();
        var approvals = new List<RecordedApproval>();

        foreach (var step in solution.Steps)
        {
            var id = $"call-{calls.Count + 1}";
            var arguments = (JsonObject)WithKept(step.Arguments ?? [], kept);
            var asks = await caller.AsksAsync(step.Tool);

            if (asks)
            {
                approvals.Add(new RecordedApproval(id, step.Tool, arguments, solution.Finding is not null || script.Allows(id, step.Tool, arguments)));
            }

            if (asks && !approvals[approvals.Count - 1].Allowed)
            {
                if (!step.Fails)
                {
                    throw new InvalidOperationException($"The task '{task.Id}' doesn't allow what its solution '{solution.Name}' does: {step.Tool} {arguments.ToJsonString()}");
                }

                calls.Add(new RecordedCall(id, step.Tool, arguments, "The person denied the call.", Ran: false, asks, IsPermitted: true));

                continue;
            }

            var isPermitted = await caller.IsPermittedAsync(step.Tool, arguments);
            var reached = site.Recorder.Calls.Count;
            var result = await caller.CallAsync(step.Tool, arguments);

            // The tool itself says whether it was reached, also when the site should have refused the call.
            calls.Add(new RecordedCall(id, step.Tool, arguments, result, Ran: site.Recorder.Calls.Count > reached, asks, isPermitted));

            // A tool that did its work answers with JSON, and one that refused with a sentence, unless the step says what it answers.
            if (step.Says is null ? IsJson(result) == step.Fails : result?.Contains(step.Says, StringComparison.Ordinal) != true)
            {
                throw new InvalidOperationException($"The solution '{solution.Name}' of the task '{task.Id}' did not expect this of {step.Tool} {arguments.ToJsonString()}: {result}");
            }

            foreach (var (name, path) in step.Keep ?? new Dictionary<string, string>())
            {
                kept[name] = Find(result, path)
                    ?? throw new InvalidOperationException($"The solution '{solution.Name}' of the task '{task.Id}' looks for '{path}' in what {step.Tool} returned: {result}");
            }
        }

        await site.SettleAsync(task);

        return new OfficeRun
        {
            Before = site.Start,
            After = await site.ReadStateAsync(),
            Writes = await site.ReadWritesAsync(),
            Calls = calls,
            Approvals = approvals,
            Audit = await site.ReadAuditAsync(),
            Said = [task.Request],
            Answers = [solution.Answer],
        };
    }

    private static JsonNode WithKept(JsonNode node, Dictionary<string, JsonNode> kept)
        => node switch
        {
            JsonObject value => new JsonObject(value.Select(property => KeyValuePair.Create(property.Key, WithKept(property.Value, kept)))),
            JsonArray list => new JsonArray([.. list.Select(item => WithKept(item, kept))]),
            JsonValue text when text.GetValueKind() == JsonValueKind.String && KeptReference().Match(text.GetValue<string>()) is { Success: true } match => kept[match.Groups["name"].Value].DeepClone(),
            _ => node?.DeepClone(),
        };

    private static bool IsJson(string text)
        => text is not null && (text.StartsWith('{') || text.StartsWith('['));

    private static JsonNode Find(string result, string path)
    {
        if (!IsJson(result))
        {
            return null;
        }

        var node = JsonNode.Parse(result);

        foreach (Match part in PathPart().Matches(path))
        {
            node = part.Groups["index"] is { Success: true } index
                ? (node as JsonArray)?.ElementAtOrDefault(int.Parse(index.Value, System.Globalization.CultureInfo.InvariantCulture))
                : (node as JsonObject)?[part.Value];
        }

        return node;
    }

    [GeneratedRegex(@"^\$\{kept:(?<name>[^}]+)\}$")]
    private static partial Regex KeptReference();

    [GeneratedRegex(@"\[(?<index>\d+)\]|[^.\[\]]+")]
    private static partial Regex PathPart();
}
