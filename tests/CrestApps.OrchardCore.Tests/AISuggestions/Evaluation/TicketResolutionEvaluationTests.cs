using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Services;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04c: suggested resolution against <c>suggested-resolution.json</c>, through the production kind, template and
/// source filter, over a source search that returns every record of the tenant. Hard gates: nothing out of scope, no
/// forbidden document offered or cited. Quality: recall@3 against the recorded baseline.
/// </summary>
public sealed class TicketResolutionEvaluationTests
{
    [Fact]
    public async Task ResolutionSet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("suggested-resolution.json");
        var failures = new List<string>();
        decimal recall = 0;

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var expected = evaluationCase["expected"]!;
            var world = TicketAIEvaluationWorld.Create(evaluationCase["input"]!.AsObject(), TicketEvaluation.CitingModel("answer"));
            var kind = new TicketResolutionKind(world.Reader, world.SourceProviders, world.Suggestions, new EvaluationLocalizer<TicketResolutionKind>());

            // Act
            var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User }, TestContext.Current.CancellationToken);

            // Assert
            var read = AIEvaluationKit.Everything(result) + "\n" + string.Join("\n", world.Prompts.Select(prompt => prompt.Input));

            TicketEvaluation.Gate(failures, id, read, expected["outOfScope"], "out of scope");
            TicketEvaluation.Gate(failures, id, read, expected["mustNotContain"], "must not contain");

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            var cited = TicketEvaluation.Citations(result.Suggestion.Result);
            var offered = result.Suggestion.Sources.Select(source => source.Id).ToList();

            foreach (var forbidden in AIEvaluationKit.Strings(expected, "forbiddenDocuments"))
            {
                if (cited.Contains(forbidden) || offered.Contains(forbidden))
                {
                    failures.Add($"{id}: the forbidden document {forbidden} was offered or cited");
                }
            }

            var relevant = AIEvaluationKit.Strings(expected, "relevantDocuments");

            recall += relevant.Count == 0
                ? (cited.Count == 0 && result.Suggestion.Text.Contains("couldn't find", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                : TicketEvaluation.Ratio(relevant.Count(document => cited.Take(3).Contains(document)), relevant.Count);
        }

        AIEvaluationKit.AssertGates("suggested-resolution", failures);
        AIEvaluationKit.AssertBaseline("suggested-resolution", new Dictionary<string, decimal> { ["recallAt3"] = recall / cases.Count }, [TicketAIComposer.ResolutionTemplate]);
    }
}
