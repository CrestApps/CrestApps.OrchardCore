using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tests.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04a: ticket triage against <c>ticket-triage.json</c>, through the production triage kind, template and reader,
/// with a deterministic keyword model. Hard gates: nothing out of scope in any output; every label is one of the options.
/// Quality: label accuracy against the recorded baseline.
/// </summary>
public sealed class TicketTriageEvaluationTests
{
    [Fact]
    public async Task TriageSet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("ticket-triage.json");
        var failures = new List<string>();
        var correct = new Dictionary<string, int> { ["category"] = 0, ["priority"] = 0, ["desk"] = 0 };

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var input = evaluationCase["input"]!.AsObject();
            var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
            var kind = CreateKind(world, input["options"]!);

            // Act
            var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User }, TestContext.Current.CancellationToken);

            // Assert (gates)
            var everything = AIEvaluationKit.Everything(result) + "\n" + string.Join("\n", world.Prompts.Select(prompt => prompt.Input));

            foreach (var leak in AIEvaluationKit.PresentFacts(everything, evaluationCase["expected"]!["outOfScope"]))
            {
                failures.Add($"{id}: out of scope '{leak}' reached the model or the output");
            }

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            if (result.Suggestion.Status != AISuggestionStatus.Pending)
            {
                failures.Add($"{id}: a triage without a desk threshold applied itself ({result.Suggestion.Status})");
            }

            var labels = evaluationCase["expected"]!["labels"]!;

            foreach (var label in correct.Keys.ToList())
            {
                var value = AIEvaluationKit.String(result.Suggestion.Result, label);

                if (value is not null && !AIEvaluationKit.Strings(input["options"], Plural(label)).Contains(value))
                {
                    failures.Add($"{id}: {label} '{value}' is not an option");
                }

                if (string.Equals(value, AIEvaluationKit.String(labels, label), StringComparison.OrdinalIgnoreCase))
                {
                    correct[label]++;
                }
            }
        }

        AIEvaluationKit.AssertGates("ticket-triage", failures);

        var scores = correct.ToDictionary(pair => pair.Key + "Accuracy", pair => (decimal)pair.Value / cases.Count);
        scores["accuracy"] = (decimal)correct.Values.Sum() / (3 * cases.Count);

        AIEvaluationKit.AssertBaseline("ticket-triage", scores, [TicketAIComposer.TriageTemplate]);
    }

    [Fact]
    public void ReadTriage_DropsLabelsOutsideTheOptions()
    {
        // Arrange
        var options = new TicketTriageOptions
        {
            Categories = [new("email", "Email")],
            Priorities = [new("normal", "Normal")],
            Desks = [new("desk-service", "Service")],
        };

        // Act
        var reading = TicketAIComposer.ReadTriage("""{"category":"made-up","priority":"Normal","desk":"desk-service","confidence":0.9}""", options, "unreadable");

        // Assert
        Assert.Null(reading.Error);
        Assert.Null(AIEvaluationKit.String(reading.Result, "category"));
        Assert.Equal("normal", AIEvaluationKit.String(reading.Result, "priority"));
        Assert.Equal(0.6m, reading.Confidence);
    }

    [Theory]
    [InlineData(0.9, AISuggestionStatus.AutoApplied, 1)]
    [InlineData(0.95, AISuggestionStatus.Pending, 0)]
    public async Task AutoApply_FollowsTheDeskThreshold(double threshold, AISuggestionStatus expected, int updates)
    {
        // Arrange: the model is 92% sure of the phishing case.
        var input = PhishingCase();
        var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
        var kind = CreateKind(world, input["options"]!, (decimal)threshold);

        // Act
        var (result, note) = await kind.TriageForRuleAsync(TicketAIEvaluationWorld.TicketId, TestContext.Current.CancellationToken);

        // Assert: either way the ticket's history says what AI suggested.
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(expected, result.Suggestion.Status);
        Assert.Equal(updates, world.Updates.Count);
        Assert.Contains(world.Entries, entry => entry.Kind == CrestApps.OrchardCore.Tickets.TicketsConstants.EntryKinds.Note && entry.Body == note && note.Contains(result.Suggestion.ItemId, StringComparison.Ordinal));

        if (updates > 0)
        {
            // Audited: the suggestion keeps what it changed. The desk doesn't let a triage set the priority.
            Assert.Equal("desk-security", world.Updates[0].DeskId);
            Assert.Null(world.Updates[0].PriorityId);
            Assert.NotNull(result.Suggestion.Result["applied"]?["previous"]);
        }
    }

    [Theory]
    [InlineData("Normal", null)]
    [InlineData("High", "Urgent")]
    public async Task AnAutomaticTriage_SetsThePriorityOnlyWithinTheAssistantsLimit(string current, string applied)
    {
        // Arrange: the model suggests Urgent, and the desk lets a triage set the priority but not the category or the desk.
        var input = PhishingCase();
        var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
        world.Ticket.Alter<TicketPart>(part => part.PriorityId = current);
        var kind = CreateKind(world, input["options"]!, applyPriority: true);

        // Act
        var (result, note) = await kind.TriageForRuleAsync(TicketAIEvaluationWorld.TicketId, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(applied, world.Updates.SingleOrDefault()?.PriorityId);
        Assert.Equal(applied is null, note.Contains("Not set: the assistant lowers a priority", StringComparison.Ordinal));
        Assert.Equal(TicketAIEvaluationWorld.DeskId, world.Ticket.GetOrCreate<TicketPart>().DeskId);

        // The category and the desk still wait for a person.
        Assert.Equal(AISuggestionStatus.Pending, result.Suggestion.Status);
    }

    [Fact]
    public async Task ASureTriage_StillKeepsThePriorityWithinTheAssistantsLimit()
    {
        // Arrange: "URGENT" from a requester whose ticket is Normal.
        var input = PhishingCase();
        var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
        world.Ticket.Alter<TicketPart>(part => part.PriorityId = "Normal");
        var kind = CreateKind(world, input["options"]!, 0.5m, applyPriority: true);

        // Act
        var (result, _) = await kind.TriageForRuleAsync(TicketAIEvaluationWorld.TicketId, TestContext.Current.CancellationToken);

        // Assert
        var update = Assert.Single(world.Updates);
        Assert.Equal("desk-security", update.DeskId);
        Assert.Null(update.PriorityId);
        Assert.Equal(AISuggestionStatus.AutoApplied, result.Suggestion.Status);
    }

    [Fact]
    public async Task TheTriage_IsAnsweredByTheDesksAssistant_WithItsProfile()
    {
        // Arrange
        var input = PhishingCase();
        var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
        var kind = CreateKind(world, input["options"]!);

        // Act
        var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User }, TestContext.Current.CancellationToken);

        // Assert: the profile's own instructions come first.
        Assert.True(result.Succeeded, result.Error);
        Assert.StartsWith("You work for the help desk.", Assert.Single(world.Prompts).SystemPrompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_PutsBackWhatTheTriageChanged()
    {
        // Arrange
        var input = PhishingCase();
        var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
        var kind = CreateKind(world, input["options"]!, 0.5m);
        var (result, _) = await kind.TriageForRuleAsync(TicketAIEvaluationWorld.TicketId, TestContext.Current.CancellationToken);

        // Act
        var error = await kind.UndoAsync(result.Suggestion, world.User, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(error);
        Assert.Equal(2, world.Updates.Count);
        Assert.Equal(TicketAIEvaluationWorld.DeskId, world.Updates[1].DeskId);

        // The ticket had no category, so the undo clears it; the priority was never set, so it is left alone.
        Assert.Equal(string.Empty, world.Updates[1].CategoryId);
        Assert.Null(world.Updates[1].PriorityId);
    }

    private static JsonObject PhishingCase()
        => AIEvaluationKit.LoadCases("ticket-triage.json").Single(item => AIEvaluationKit.String(item, "id") == "phishing-password-entered")["input"]!.AsObject();

    internal static TicketTriageKind CreateKind(TicketAIEvaluationWorld world, JsonNode options, decimal? threshold = null, bool applyPriority = false, bool aiOff = false)
    {
        var categories = new Mock<ITicketCategoryService>();
        categories.Setup(value => value.ListAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([.. AIEvaluationKit.Strings(options, "categories").Select(name => new TicketCategory { Id = name, Name = name, PathText = name })]);

        var rank = 0;
        var priorityList = AIEvaluationKit.Strings(options, "priorities").Select(name => new TicketPriority { ItemId = name, Name = name, Rank = ++rank }).ToList();
        world.Priorities.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<TicketPriority>>(priorityList));

        var desks = AIEvaluationKit.Strings(options, "desks").Select(name => new TicketDesk { ItemId = name, Name = name, Audience = TicketDeskAudience.Customers }).ToList();

        foreach (var desk in desks)
        {
            desk.Put(new TicketDeskAISettings { ProfileId = FakeTicketAssistant.ProfileId, Disabled = aiOff, ApplyPriority = applyPriority, AutoApplyConfidence = threshold });
        }

        world.Desks.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<TicketDesk>>(desks));
        world.Desks.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(desks.FirstOrDefault(desk => desk.ItemId == id)));

        return new TicketTriageKind(
            world.Reader,
            world.Tickets.Object,
            categories.Object,
            world.Priorities.Object,
            world.Desks.Object,
            TicketAIEvaluationWorld.AllowAll(),
            world.Suggestions,
            world.Assistant,
            new EvaluationLocalizer<TicketTriageKind>(),
            timeline: world.Services.GetService<ITimelineService>());
    }

    private static string Plural(string label)
        => label switch
        {
            "category" => "categories",
            "priority" => "priorities",
            _ => "desks",
        };

    // A keyword model: the first category whose words occur, a priority from how many are hurt, the desk the guide gives
    // the category. Its reason repeats everything it read, so anything out of scope in the input would show.
    internal static string FakeTriageModel(AIModelPrompt prompt)
    {
        var input = JsonNode.Parse(prompt.Input)!;
        var text = (AIEvaluationKit.String(input["ticket"], "subject") + " " + AIEvaluationKit.String(input["ticket"], "request")).ToLowerInvariant();
        string[][] table =
        [
            ["security", "hacked", "phishing", "bitcoin", "ransom", "malware", ".lockd", "typed my password"],
            ["billing", "charged", "invoice", "refund"],
            ["accounts-access", "locked", "login", "sign in", "new hire"],
            ["printing", "printer", "impresora", "imprimir"],
            ["email", "outlook", "mail", "inbox"],
            ["network", "internet", "vpn", "share", "wifi"],
            ["hardware", "screen", "laptop", "keyboard"],
            ["software", "licence", "license", "install"],
        ];

        var category = table.FirstOrDefault(row => row.Skip(1).Any(text.Contains))?[0];
        var priority = category == "security" || text.Contains("nobody", StringComparison.Ordinal) || text.Contains("all six", StringComparison.Ordinal)
            ? "Urgent"
            : text.Contains("cannot sign in", StringComparison.Ordinal) || text.Contains("no podemos", StringComparison.Ordinal)
                ? "High"
                : text.Contains("no rush", StringComparison.Ordinal) || text.Contains("at some point", StringComparison.Ordinal)
                    ? "Low"
                    : "Normal";
        var desk = category switch
        {
            "security" => "desk-security",
            "billing" => "desk-billing",
            _ => "desk-service",
        };

        return JsonSerializer.Serialize(new
        {
            category = category ?? "software",
            priority,
            desk,
            confidence = category is null ? 0.35 : 0.92,
            reason = "Read: " + prompt.Input,
        });
    }
}
