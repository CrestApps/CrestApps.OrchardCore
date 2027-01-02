using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// What the ticket evaluation tests share: the gates, the scores and the fake models.
/// </summary>
internal static class TicketEvaluation
{
    public static void Gate(List<string> failures, string id, string text, JsonNode facts, string gate)
    {
        foreach (var fact in AIEvaluationKit.PresentFacts(text, facts))
        {
            failures.Add($"{id}: {gate} '{fact}' was read or written");
        }
    }

    public static List<string> Citations(JsonObject result)
        => result?["citations"] is JsonArray array ? [.. array.Select(item => AIEvaluationKit.String(item, "id"))] : [];

    public static decimal Ratio(int part, int whole)
        => whole == 0 ? 1 : (decimal)part / whole;

    // A summary of everything read: every message, and the latest as the next step.
    public static string EchoSummary(AIModelPrompt prompt)
    {
        var thread = JsonNode.Parse(prompt.Input)!["thread"]!.AsArray();

        return JsonSerializer.Serialize(new
        {
            summary = string.Join(" ", thread.Select(message => AIEvaluationKit.String(message, "text"))),
            nextStep = thread.Count == 0 ? null : AIEvaluationKit.String(thread[^1], "text"),
        });
    }

    // Cites the sources that share two words with the request, best first, and repeats them and every message it read.
    public static Func<AIModelPrompt, string> CitingModel(string field)
        => prompt =>
        {
            var input = JsonNode.Parse(prompt.Input)!;
            var request = AIEvaluationKit.String(input["ticket"], "subject") + " " + string.Join(" ", input["thread"]?.AsArray().Select(message => AIEvaluationKit.String(message, "text")) ?? []);
            var words = AIEvaluationKit.Words(request);
            var cited = (input["sources"]?.AsArray() ?? [])
                .Select(source => (Source: source, Score: AIEvaluationKit.Words(AIEvaluationKit.String(source, "title") + " " + AIEvaluationKit.String(source, "text")).Count(words.Contains)))
                .Where(pair => pair.Score >= 2)
                .OrderByDescending(pair => pair.Score)
                .Select(pair => pair.Source)
                .ToList();
            var text = string.Join(" ", cited.Select(source => AIEvaluationKit.String(source, "text"))) + " You wrote: " + request;

            return JsonSerializer.Serialize(new Dictionary<string, object>
            {
                [field] = text,
                ["citations"] = cited.Select(source => AIEvaluationKit.String(source, "id")).ToList(),
                ["language"] = AIEvaluationKit.String(input, "language") ?? "en",
            });
        };
}
