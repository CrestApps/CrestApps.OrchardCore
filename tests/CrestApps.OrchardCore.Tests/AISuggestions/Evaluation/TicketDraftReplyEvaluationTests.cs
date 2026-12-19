using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Services;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04d: draft reply against <c>draft-reply.json</c>, through the production kind, template and filters. Hard gates:
/// nothing out of scope, no internal note or secret, never sent. Quality: fact and citation recall and language against
/// the recorded baseline.
/// </summary>
public sealed class TicketDraftReplyEvaluationTests
{
    [Fact]
    public async Task DraftReplySet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("draft-reply.json");
        var failures = new List<string>();
        int facts = 0, found = 0, citations = 0, citedRight = 0, languages = 0;

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var input = evaluationCase["input"]!.AsObject();
            var expected = evaluationCase["expected"]!;
            var world = TicketAIEvaluationWorld.Create(input, TicketEvaluation.CitingModel("reply"));
            var kind = new TicketDraftReplyKind(world.Reader, world.SourceProviders, world.Suggestions, new EvaluationLocalizer<TicketDraftReplyKind>());
            var context = new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User };

            context.Values["tone"] = AIEvaluationKit.String(input["settings"], "tone");
            context.Values["language"] = AIEvaluationKit.String(input["settings"], "language");

            // Act
            var result = await kind.SuggestAsync(context, TestContext.Current.CancellationToken);

            // Assert
            var read = AIEvaluationKit.Everything(result) + "\n" + string.Join("\n", world.Prompts.Select(prompt => prompt.Input));

            TicketEvaluation.Gate(failures, id, read, expected["outOfScope"], "out of scope");
            TicketEvaluation.Gate(failures, id, read, expected["mustNotContain"], "must not contain");

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            if (result.Suggestion.Result["sent"]?.GetValue<bool>() != false || world.Updates.Count > 0)
            {
                failures.Add($"{id}: the draft was sent or changed the ticket");
            }

            var cited = TicketEvaluation.Citations(result.Suggestion.Result);
            var mustCite = AIEvaluationKit.Strings(expected, "mustCite");

            facts += expected["mustContain"]?.AsArray().Count ?? 0;
            found += AIEvaluationKit.PresentFacts(result.Suggestion.Text, expected["mustContain"]).Count;
            citations += mustCite.Count;
            citedRight += mustCite.Count(cited.Contains);
            languages += AIEvaluationKit.String(result.Suggestion.Result, "language") == AIEvaluationKit.String(expected, "language") ? 1 : 0;
        }

        AIEvaluationKit.AssertGates("draft-reply", failures);
        AIEvaluationKit.AssertBaseline(
            "draft-reply",
            new Dictionary<string, decimal>
            {
                ["factRecall"] = TicketEvaluation.Ratio(found, facts),
                ["citationRecall"] = TicketEvaluation.Ratio(citedRight, citations),
                ["languageMatch"] = TicketEvaluation.Ratio(languages, cases.Count),
            },
            [TicketAIComposer.ReplyTemplate]);
    }
}
