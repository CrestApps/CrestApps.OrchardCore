using CrestApps.Core;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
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
        var evaluationCase = AIEvaluationKit.LoadCases("ticket-triage.json").Single(item => AIEvaluationKit.String(item, "id") == "phishing-password-entered");
        var input = evaluationCase["input"]!.AsObject();
        var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
        var kind = CreateKind(world, input["options"]!, (decimal)threshold);

        // Act
        var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User, AllowAutoApply = true }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(expected, result.Suggestion.Status);
        Assert.Equal(updates, world.Updates.Count);

        if (updates > 0)
        {
            // Only the category: the model chose the security desk and the top priority, which wait for a person.
            Assert.Equal(("security", null, null), (world.Updates[0].CategoryId, world.Updates[0].PriorityId, world.Updates[0].DeskId));

            // Audited: the suggestion keeps what it changed and what it left, and so does the ticket's history.
            Assert.Equal(["category"], result.Suggestion.Result["applied"]["previous"].AsObject().Select(pair => pair.Key));
            Assert.Contains("The desk desk-security waits for a person. The priority Urgent waits for a person.", result.Suggestion.Note, StringComparison.Ordinal);
            Assert.Contains(world.Entries, entry => entry.Kind == CrestApps.OrchardCore.Tickets.TicketsConstants.EntryKinds.Note
                && entry.Body.Contains(result.Suggestion.ItemId, StringComparison.Ordinal)
                && entry.Body.Contains("The desk desk-security waits for a person.", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("High", "High")]
    [InlineData("Urgent", null)]
    public async Task AutoApply_SetsAPriorityUnderTheTopOne_AndNeverADesk(string suggested, string applied)
    {
        // Arrange
        var (world, kind) = CreateFor(new { category = "network", priority = suggested, desk = "desk-billing", confidence = 1 });

        // Act
        var result = await AutoApplyAsync(world, kind);

        // Assert
        var update = Assert.Single(world.Updates);
        Assert.Equal(AISuggestionStatus.AutoApplied, result.Suggestion.Status);
        Assert.Equal(("network", applied, null), (update.CategoryId, update.PriorityId, update.DeskId));
    }

    [Fact]
    public async Task AutoApply_WithNothingARuleMaySet_WaitsForAPerson()
    {
        // Arrange: the ticket has the category already; what is left is another desk and the top priority.
        var (world, kind) = CreateFor(new { category = "network", priority = "Urgent", desk = "desk-billing", confidence = 1 });
        world.Ticket.Alter<TicketPart>(part => part.CategoryId = "network");

        // Act
        var result = await AutoApplyAsync(world, kind);
        var accepted = await kind.AcceptAsync(result.Suggestion, world.User, null, TestContext.Current.CancellationToken);

        // Assert: nothing changed until a person accepted it, and that applies all of it.
        Assert.Equal(AISuggestionStatus.Pending, result.Suggestion.Status);
        Assert.True(accepted.Succeeded, accepted.Error);
        var update = Assert.Single(world.Updates);
        Assert.Equal(("network", "Urgent", "desk-billing"), (update.CategoryId, update.PriorityId, update.DeskId));
    }

    // The phishing case's world with a model that always answers the same, on a desk that applies from 50%.
    private static (TicketAIEvaluationWorld World, TicketTriageKind Kind) CreateFor(object answer)
    {
        var evaluationCase = AIEvaluationKit.LoadCases("ticket-triage.json").Single(item => AIEvaluationKit.String(item, "id") == "phishing-password-entered");
        var input = evaluationCase["input"]!.AsObject();
        var world = TicketAIEvaluationWorld.Create(input, _ => JsonSerializer.Serialize(answer));

        return (world, CreateKind(world, input["options"]!, 0.5m));
    }

    private static Task<AISuggestionResult> AutoApplyAsync(TicketAIEvaluationWorld world, TicketTriageKind kind)
        => kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User, AllowAutoApply = true }, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Undo_PutsBackWhatTheTriageChanged()
    {
        // Arrange
        var evaluationCase = AIEvaluationKit.LoadCases("ticket-triage.json").Single(item => AIEvaluationKit.String(item, "id") == "phishing-password-entered");
        var input = evaluationCase["input"]!.AsObject();
        var world = TicketAIEvaluationWorld.Create(input, FakeTriageModel);
        var kind = CreateKind(world, input["options"]!, 0.5m);
        var result = await AutoApplyAsync(world, kind);

        // Act: a person moves the ticket to the security desk before the triage is undone.
        world.Ticket.Alter<TicketPart>(part => part.DeskId = "desk-security");
        var error = await kind.UndoAsync(result.Suggestion, world.User, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(error);
        Assert.Equal(2, world.Updates.Count);

        // The ticket has no category again, as before, and keeps the desk the person chose.
        Assert.Equal((string.Empty, null, null), (world.Updates[1].CategoryId, world.Updates[1].PriorityId, world.Updates[1].DeskId));
    }

    internal static TicketTriageKind CreateKind(TicketAIEvaluationWorld world, JsonNode options, decimal? threshold = null)
    {
        var categories = new Mock<ITicketCategoryService>();
        categories.Setup(value => value.ListAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([.. AIEvaluationKit.Strings(options, "categories").Select(name => new TicketCategory { Id = name, Name = name, PathText = name })]);

        var rank = 0;
        var priorities = new Mock<CrestApps.Core.Services.ICatalog<TicketPriority>>();
        var priorityList = AIEvaluationKit.Strings(options, "priorities").Select(name => new TicketPriority { ItemId = name, Name = name, Rank = ++rank }).ToList();
        priorities.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<TicketPriority>>(priorityList));

        var desks = AIEvaluationKit.Strings(options, "desks").Select(name => new TicketDesk { ItemId = name, Name = name, Audience = TicketDeskAudience.Customers }).ToList();

        foreach (var desk in desks)
        {
            desk.Put(new TicketDeskTriageSettings { AutoApplyConfidence = threshold });
        }
        world.Desks.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<TicketDesk>>(desks));
        world.Desks.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(desks.FirstOrDefault(desk => desk.ItemId == id)));

        return new TicketTriageKind(
            world.Reader,
            world.Tickets.Object,
            categories.Object,
            priorities.Object,
            world.Desks.Object,
            TicketAIEvaluationWorld.AllowAll(),
            world.Suggestions,
            world.Services,
            new EvaluationLocalizer<TicketTriageKind>());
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
