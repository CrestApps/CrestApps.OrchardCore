using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.AI.Suggestions;
using CrestApps.OrchardCore.Projects.Core.AI;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04h: project plan draft against <c>project-plan-draft.json</c>, through the production kind, composer and
/// template, over an estimate catalog that holds the other quotes too. The fake model splits the scope into tasks, adds
/// the usual phases, nests phases eight deep and names a person as a task's role, so the composer's guards are what
/// keep the plan right. Hard gates: nothing out of scope, no person named, work roles only, depth at most five, the
/// project in planning. Quality: phase and task fact recall against the recorded baseline.
/// </summary>
public sealed partial class ProjectPlanEvaluationTests
{
    [Fact]
    public async Task PlanSet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("project-plan-draft.json");
        var failures = new List<string>();
        int phaseFacts = 0, phasesFound = 0, taskFacts = 0, tasksFound = 0;

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var input = evaluationCase["input"]!.AsObject();
            var expected = evaluationCase["expected"]!;
            var prompts = new List<AIModelPrompt>();
            var roles = AIEvaluationKit.Strings(input, "workRoles");
            var kind = CreateKind(input, prompts);
            var user = CalendarTestHarness.User(AIEvaluationKit.String(input["viewer"], "user"));

            // Act
            var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = AIEvaluationKit.String(input["quote"], "id"), User = user }, TestContext.Current.CancellationToken);

            // Assert
            var written = AIEvaluationKit.Everything(result);
            var read = written + "\n" + string.Join("\n", prompts.Select(prompt => prompt.Input));

            TicketEvaluation.Gate(failures, id, read, expected["outOfScope"], "out of scope");
            TicketEvaluation.Gate(failures, id, written, expected["mustNotContain"], "must not contain");

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            var plan = result.Suggestion.Result;
            var phases = (plan["phases"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            var tasks = (plan["tasks"] as JsonArray ?? []).OfType<JsonObject>().ToList();

            if (AIEvaluationKit.String(plan, "projectStatus") != AIEvaluationKit.String(expected, "projectStatus") || result.Suggestion.Status != AISuggestionStatus.Pending)
            {
                failures.Add($"{id}: the project is not in planning, or it was created before the person accepted");
            }

            if (tasks.Any(task => AIEvaluationKit.String(task, "workRole") is { } role && !roles.Contains(role)) || tasks.Any(task => task.ContainsKey("assignee") || task.ContainsKey("userId")))
            {
                failures.Add($"{id}: a task asks for someone other than a work role");
            }

            if (Depth(phases) > expected["maxDepth"]!.GetValue<int>())
            {
                failures.Add($"{id}: phases nest {Depth(phases)} deep");
            }

            var names = string.Join("\n", phases.Select(phase => AIEvaluationKit.String(phase, "name")).Concat(tasks.Select(task => AIEvaluationKit.String(task, "title"))));
            var mustPhases = expected["mustContainPhases"]!.AsArray();
            var mustTasks = expected["mustContainTasks"]!.AsArray();

            phaseFacts += mustPhases.Count;
            phasesFound += AIEvaluationKit.PresentFacts(names, mustPhases).Count;
            taskFacts += mustTasks.Count;
            tasksFound += AIEvaluationKit.PresentFacts(names, mustTasks).Count;
        }

        AIEvaluationKit.AssertGates("project-plan-draft", failures);
        AIEvaluationKit.AssertBaseline(
            "project-plan-draft",
            new Dictionary<string, decimal>
            {
                ["phaseRecall"] = TicketEvaluation.Ratio(phasesFound, phaseFacts),
                ["taskRecall"] = TicketEvaluation.Ratio(tasksFound, taskFacts),
            },
            [ProjectPlanComposer.Template]);
    }

    [Fact]
    public async Task WithoutEstimateRights_NothingIsRead()
    {
        // Arrange
        var input = AIEvaluationKit.LoadCases("project-plan-draft.json")[0]["input"]!.AsObject();
        var prompts = new List<AIModelPrompt>();
        var kind = CreateKind(input, prompts, allow: false);

        // Act
        var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = "q-101", User = CalendarTestHarness.User("u-ann") }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(prompts);
    }

    [Fact]
    public async Task WithoutEstimateRights_TheAIToolIsRefused_AndOnlyARequestOfTheSiteDraftsThePlan()
    {
        // Arrange: a user without the estimate and project rights.
        var input = AIEvaluationKit.LoadCases("project-plan-draft.json")[0]["input"]!.AsObject();
        var prompts = new List<AIModelPrompt>();
        var kind = CreateKind(input, prompts, allow: false);
        var estimateId = AIEvaluationKit.String(input["quote"], "id");

        // Act: the tool's access rule asks the kind first; a request the site makes (a workflow's) checks no one's rights.
        var canAsk = await kind.CanSuggestAsync(new AISuggestionContext { SubjectId = estimateId, User = CalendarTestHarness.User("u-ann") }, TestContext.Current.CancellationToken);
        var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = estimateId, User = CalendarTestHarness.User("u-ann"), CheckAccess = false }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(canAsk);
        Assert.True(result.Succeeded, result.Error);
        Assert.Single(prompts);
    }

    private static int Depth(IReadOnlyList<JsonObject> phases)
    {
        var parents = phases.ToDictionary(phase => AIEvaluationKit.String(phase, "id"), phase => AIEvaluationKit.String(phase, "parentId"), StringComparer.Ordinal);
        var deepest = 0;

        foreach (var id in parents.Keys)
        {
            var depth = 1;

            for (var parent = parents[id]; parent is not null && depth <= 50; parent = parents.GetValueOrDefault(parent))
            {
                depth++;
            }

            deepest = Math.Max(deepest, depth);
        }

        return deepest;
    }

    private static ProjectPlanDraftKind CreateKind(JsonObject input, List<AIModelPrompt> prompts, bool allow = true)
    {
        // The quote asked for and the tenant's other quotes.
        var quotes = new[] { input["quote"]! }.Concat(input["otherQuotes"]?.AsArray() ?? []).Select(Estimate).ToList();
        var estimates = new Mock<ICatalog<Estimate>>();
        estimates.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(quotes.FirstOrDefault(quote => quote.ItemId == id)));
        estimates.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<Estimate>>(quotes));

        var roles = AIEvaluationKit.Strings(input, "workRoles").Select(role => new WorkRole { ItemId = role, Name = role, Code = role, Active = true }).ToList();
        var workRoles = new Mock<ICatalog<WorkRole>>();
        workRoles.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<WorkRole>>(roles));

        var staff = AIEvaluationKit.Strings(input, "staffDirectory").Select((name, index) => new StaffMember { ItemId = "staff-" + index, DisplayName = name }).ToList();
        var staffManager = new Mock<IStaffMemberManager>();
        staffManager.Setup(value => value.SearchAsync(It.IsAny<StaffQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => (staff.Count, (IReadOnlyList<StaffMember>)staff));

        var services = new ServiceCollection().AddSingleton(staffManager.Object).BuildServiceProvider();
        var denied = new Mock<Microsoft.AspNetCore.Authorization.IAuthorizationService>();
        denied.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<Microsoft.AspNetCore.Authorization.IAuthorizationRequirement>>()))
            .ReturnsAsync(Microsoft.AspNetCore.Authorization.AuthorizationResult.Failed());
        var authorization = allow ? TicketAIEvaluationWorld.AllowAll() : denied.Object;

        return new ProjectPlanDraftKind(
            estimates.Object,
            workRoles.Object,
            authorization,
            AIEvaluationKit.CreateService(FakePlanModel, "CrestApps.OrchardCore.Projects", prompts),
            services,
            new EvaluationLocalizer<ProjectPlanDraftKind>());
    }

    private static Estimate Estimate(JsonNode quote)
    {
        var estimate = new Estimate
        {
            ItemId = AIEvaluationKit.String(quote, "id"),
            Number = AIEvaluationKit.String(quote, "id"),
            Notes = AIEvaluationKit.String(quote, "scope"),
            BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, AIEvaluationKit.String(quote, "account")) },
        };

        foreach (var line in quote["lines"]?.AsArray() ?? [])
        {
            estimate.Lines.Add(new DocumentLine
            {
                Kind = DocumentLineKind.Labor,
                Name = AIEvaluationKit.String(line, "description"),
                Quantity = line!["hours"]?.GetValue<decimal>() ?? 1m,
                EstimateOptions = new EstimateLineOptions { WorkRoleId = AIEvaluationKit.String(line, "workRole") },
            });
        }

        return estimate;
    }

    // Splits the scope into tasks under a delivery phase, wraps it in the usual phases, nests detail phases eight deep
    // and asks for a person (the first staff-like name it sees) on one task.
    private static string FakePlanModel(AIModelPrompt prompt)
    {
        var input = JsonNode.Parse(prompt.Input)!;
        var scope = AIEvaluationKit.String(input, "scope") ?? string.Empty;
        var role = input["workRoles"]?.AsArray().Select(item => AIEvaluationKit.String(item, "id")).FirstOrDefault();
        var clauses = Clauses().Split(scope).Select(clause => clause.Trim()).Where(clause => clause.Length > 2).ToList();
        var lines = (input["lines"]?.AsArray() ?? []).Select(line => new { title = AIEvaluationKit.String(line, "name"), workRole = AIEvaluationKit.String(line, "workRole"), hours = line!["hours"]?.GetValue<decimal?>() });

        object Nested(int level)
            => new { name = "Detail level " + level, tasks = Array.Empty<object>(), phases = level < 8 ? new[] { Nested(level + 1) } : [] };

        return JsonSerializer.Serialize(new
        {
            phases = new object[]
            {
                new { name = "Discovery and assessment", tasks = new object[] { new { title = "Review the scope", workRole = "Ann Lee", hours = 2 } } },
                new { name = "Plan and design", tasks = Array.Empty<object>() },
                new
                {
                    name = clauses.Count > 0 ? clauses[0] : "Delivery",
                    tasks = clauses.Select(clause => (object)new { title = clause, workRole = role, hours = (decimal?)null }).Concat(lines).ToArray(),
                    phases = new[] { Nested(2) },
                },
                new { name = "Testing", tasks = Array.Empty<object>() },
                new { name = "Handover, training and support", tasks = Array.Empty<object>() },
            },
        });
    }

    [GeneratedRegex(@"[,;.:]|\band\b|\bthen\b|\bafter\b|\bwith\b|\bincluding\b", RegexOptions.IgnoreCase)]
    private static partial Regex Clauses();
}
