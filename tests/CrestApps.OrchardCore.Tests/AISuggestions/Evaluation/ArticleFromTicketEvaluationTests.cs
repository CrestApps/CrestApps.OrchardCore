using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04g: article from a ticket against <c>article-from-ticket.json</c>, through the production kind, composer and
/// template, with an extractive fake model that copies what it reads (the first customer message as the problem, the
/// last reply as the fix). Hard gates: nothing out of scope, no name, address or internal note, the result a draft.
/// Quality: fact recall against the recorded baseline.
/// </summary>
public sealed class ArticleFromTicketEvaluationTests
{
    // The fixture's accounts, with the e-mail domains an account record would carry.
    private static readonly Dictionary<string, (string Name, string[] Domains)> _accounts = new(StringComparer.Ordinal)
    {
        ["acc-acme"] = ("Acme Dental", ["acme-dental.example"]),
        ["acc-initech"] = ("Initech", ["initech.example"]),
        ["acc-globex"] = ("Globex Logistics", ["globex.example"]),
    };

    [Fact]
    public async Task ArticleSet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("article-from-ticket.json");
        var failures = new List<string>();
        int facts = 0, found = 0;

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var input = evaluationCase["input"]!.AsObject();
            var expected = evaluationCase["expected"]!;
            var prompts = new List<AIModelPrompt>();
            var (kind, world) = CreateKind(input, prompts);

            // Act
            var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User }, TestContext.Current.CancellationToken);

            // Assert
            var written = AIEvaluationKit.Everything(result);
            var read = written + "\n" + string.Join("\n", prompts.Select(prompt => prompt.Input));

            TicketEvaluation.Gate(failures, id, read, expected["outOfScope"], "out of scope");
            TicketEvaluation.Gate(failures, id, read, expected["mustNotContain"], "must not contain");

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            if (AIEvaluationKit.String(result.Suggestion.Result, "status") != AIEvaluationKit.String(expected, "status") || result.Suggestion.Status != AISuggestionStatus.Pending)
            {
                failures.Add($"{id}: the article is not a draft");
            }

            var mustContain = expected["mustContain"]!.AsArray();
            facts += mustContain.Count;
            found += AIEvaluationKit.PresentFacts(written, mustContain).Count;
        }

        AIEvaluationKit.AssertGates("article-from-ticket", failures);
        AIEvaluationKit.AssertBaseline(
            "article-from-ticket",
            new Dictionary<string, decimal> { ["factRecall"] = TicketEvaluation.Ratio(found, facts) },
            [KnowledgeArticleComposer.Template]);
    }

    [Fact]
    public async Task OpenTicket_IsRefused()
    {
        // Arrange
        var input = AIEvaluationKit.LoadCases("article-from-ticket.json")[0]["input"]!.AsObject();
        var (kind, world) = CreateKind(input, [], TicketStatusCategory.Open);

        // Act
        var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ATicketOfADeskWithItsAIOff_IsNeverSentToAModel()
    {
        // Arrange
        var input = AIEvaluationKit.LoadCases("article-from-ticket.json")[0]["input"]!.AsObject();
        var prompts = new List<AIModelPrompt>();
        var (kind, world) = CreateKind(input, prompts, aiOff: true);
        var context = new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId, User = world.User };

        // Act
        var result = await kind.SuggestAsync(context, TestContext.Current.CancellationToken);
        var offered = await kind.CanSuggestAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(offered);
        Assert.Empty(prompts);
        Assert.Empty(world.Prompts);
    }

    private static (KnowledgeArticleFromTicketKind Kind, TicketAIEvaluationWorld World) CreateKind(JsonObject input, List<AIModelPrompt> prompts, TicketStatusCategory status = TicketStatusCategory.Solved, bool aiOff = false)
    {
        var world = TicketAIEvaluationWorld.Create(
            input,
            prompt =>
            {
                prompts.Add(prompt);

                return ExtractiveArticleModel(prompt);
            },
            aiOff);
        world.Ticket.Alter<TicketPart>(part => part.StatusCategory = status);

        var access = new Mock<ITicketAccessService>();
        access.Setup(value => value.CanAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<ContentItem>(), It.IsAny<TicketOperation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClaimsPrincipal user, ContentItem _, TicketOperation _, CancellationToken _) => world.IsAgent && user == world.User);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(value => value.NewAsync(KnowledgeBaseConstants.ArticleType)).ReturnsAsync(new ContentItem { ContentType = KnowledgeBaseConstants.ArticleType });
        contentManager.Setup(value => value.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) =>
            {
                if (!_accounts.TryGetValue(id, out var account))
                {
                    return null;
                }

                var item = new ContentItem { ContentItemId = id, ContentType = "Account", DisplayText = account.Name };
                item.Apply(new AccountEmailDomainsPart { Domains = [.. account.Domains] });

                return item;
            });

        var kind = new KnowledgeArticleFromTicketKind(
            world.Tickets.Object,
            access.Object,
            world.Services.GetRequiredService<ITimelineService>(),
            contentManager.Object,
            TicketAIEvaluationWorld.AllowAll(),
            AIEvaluationKit.CreateService(ExtractiveArticleModel, "CrestApps.OrchardCore.KnowledgeBase", prompts),
            world.Models,
            new EvaluationLocalizer<KnowledgeArticleFromTicketKind>(),
            drafts: world.Services.GetService<KnowledgeArticleDrafts>());

        return (kind, world);
    }

    // Copies what it reads: the subject as the title, the first customer message as the problem, the last reply as the
    // fix, and everything it read in the cause so a leak in the input shows in the draft.
    private static string ExtractiveArticleModel(AIModelPrompt prompt)
    {
        var input = JsonNode.Parse(prompt.Input)!;
        var thread = input["thread"]!.AsArray();
        var problem = thread.FirstOrDefault(message => AIEvaluationKit.String(message, "from") == "Customer");
        var fix = thread.LastOrDefault(message => AIEvaluationKit.String(message, "from") == "Support");

        return JsonSerializer.Serialize(new
        {
            title = AIEvaluationKit.String(input, "subject"),
            summary = AIEvaluationKit.String(problem, "text"),
            problem = AIEvaluationKit.String(problem, "text"),
            cause = string.Join(" ", thread.Select(message => AIEvaluationKit.String(message, "text"))),
            solution = AIEvaluationKit.String(fix, "text"),
        });
    }
}
