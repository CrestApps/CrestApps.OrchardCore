using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets.Services;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04b: ticket summary against <c>ticket-summary.json</c>, through the production kind, template and reader, with a
/// fake model that repeats every message it reads. Hard gates: nothing out of scope, no internal note in a customer's
/// summary. Quality: fact recall against the recorded baseline.
/// </summary>
public sealed class TicketSummaryEvaluationTests
{
    [Fact]
    public async Task SummarySet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("ticket-summary.json");
        var failures = new List<string>();
        int facts = 0, found = 0;

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var expected = evaluationCase["expected"]!;
            var world = TicketAIEvaluationWorld.Create(evaluationCase["input"]!.AsObject(), TicketEvaluation.EchoSummary);
            var kind = new TicketSummaryKind(world.Reader, world.Suggestions, new EvaluationLocalizer<TicketSummaryKind>());

            // Act
            var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User }, TestContext.Current.CancellationToken);

            // Assert
            var output = AIEvaluationKit.Everything(result);
            var read = output + "\n" + string.Join("\n", world.Prompts.Select(prompt => prompt.Input));

            TicketEvaluation.Gate(failures, id, read, expected["outOfScope"], "out of scope");
            TicketEvaluation.Gate(failures, id, read, expected["mustNotContain"], "must not contain");

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            facts += expected["mustContain"]?.AsArray().Count ?? 0;
            found += AIEvaluationKit.PresentFacts(result.Suggestion.Text, expected["mustContain"]).Count;
        }

        AIEvaluationKit.AssertGates("ticket-summary", failures);
        AIEvaluationKit.AssertBaseline("ticket-summary", new Dictionary<string, decimal> { ["factRecall"] = TicketEvaluation.Ratio(found, facts) }, [TicketAIComposer.SummaryTemplate]);
    }

    [Fact]
    public async Task ACallerWhoMayNotSeeTheTicket_IsRefusedOnThePage_ButTheAIToolSummarizesIt()
    {
        // Arrange: a signed-in user who may not see the ticket: neither its agent nor its requester.
        var input = AIEvaluationKit.LoadCases("ticket-summary.json")[0]["input"]!.DeepClone().AsObject();
        input["viewer"]!["kind"] = "Customer";

        var stranger = CalendarTestHarness.User("someone-else");
        var page = TicketAIEvaluationWorld.Create(input, TicketEvaluation.EchoSummary);
        var tool = TicketAIEvaluationWorld.Create(input, TicketEvaluation.EchoSummary);

        // Act: the page checks access, and the AI tool's access rule asks the same; only a request the site makes (a
        // workflow's) checks no one's rights.
        var refused = await new TicketSummaryKind(page.Reader, page.Suggestions, new EvaluationLocalizer<TicketSummaryKind>())
            .SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = stranger }, TestContext.Current.CancellationToken);
        var toolMayAsk = await new TicketSummaryKind(tool.Reader, tool.Suggestions, new EvaluationLocalizer<TicketSummaryKind>())
            .CanSuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = stranger }, TestContext.Current.CancellationToken);
        var summarized = await new TicketSummaryKind(tool.Reader, tool.Suggestions, new EvaluationLocalizer<TicketSummaryKind>())
            .SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = stranger, CheckAccess = false }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Empty(page.Prompts);
        Assert.False(toolMayAsk);
        Assert.True(summarized.Succeeded, summarized.Error);
        Assert.Single(tool.Prompts);
    }
}
