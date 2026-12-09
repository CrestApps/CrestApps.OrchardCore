using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.AI;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.Workforce;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Dispatch;

/// <summary>
/// The technician's own visit tools: they work only for the signed-in person with the Field page's permission, on the
/// staff member linked to their user, list and change only that person's visits, and apply changes through the field sync
/// service as the Field page does.
/// </summary>
public sealed class MyVisitsAIToolTests
{
    private static readonly string _portal = WorkforcePermissions.UseWorkforcePortal.Name;

    public static TheoryData<string> ToolNames => new() { ListMyVisitsTool.ToolName, SetMyVisitStatusTool.ToolName, RecordMyVisitWorkTool.ToolName };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesSomeoneNotSignedIn_WithoutTheFieldPagesPermission_OrNotLinkedToAStaffMember(string toolName)
    {
        // Arrange
        await using var kit = await DispatchKit.CreateAsync();
        var jobs = await JobsAsync(kit);
        var visit = jobs.AnasVisit;
        var arguments = new Dictionary<string, object> { ["visit"] = visit.Number, ["status"] = "EnRoute", ["note"] = "On my way." };

        // Act
        var anonymous = await InvokeAsync(kit, toolName, new ClaimsPrincipal(new ClaimsIdentity()), arguments);
        var lacking = await InvokeAsync(kit, toolName, CalendarTestHarness.User("user-ana-field", "AccessAdminPanel"), arguments);
        var stranger = await InvokeAsync(kit, toolName, CalendarTestHarness.User("user-nobody", _portal), arguments);
        var after = Assert.Single(await kit.VisitsOfAsync(jobs.AnasOrder.ItemId));

        // Assert
        Assert.Equal(MyVisitToolBase.SignInRequired, anonymous);
        Assert.Equal(MyVisitToolBase.NotAllowed, lacking);
        Assert.Equal(MyVisitToolBase.NotAWorker, stranger);
        Assert.Equal(VisitStatus.Scheduled, after.Status);
    }

    [Fact]
    public async Task ListMyVisits_ListsOnlyTheTechniciansOwnVisits_AndGivesOneInFullWithItsChecklist()
    {
        // Arrange
        await using var kit = await DispatchKit.CreateAsync();
        var jobs = await JobsAsync(kit, order => order.Checklists =
        [
            new WorkOrderChecklist { Name = "Safety", Questions = [new ChecklistQuestion { Id = "co", Text = "CO alarm works", Kind = ChecklistQuestionKind.YesNo, Required = true }] },
        ]);
        var (workOrder, visit, bensVisit) = (jobs.AnasOrder, jobs.AnasVisit, jobs.BensVisit);
        var ana = Technician("Ana Field");

        // Act
        var list = JsonElement.Parse(await InvokeAsync(kit, ListMyVisitsTool.ToolName, ana, []));
        var one = JsonElement.Parse(await InvokeAsync(kit, ListMyVisitsTool.ToolName, ana, new() { ["visit"] = workOrder.Number }));
        var someoneElses = await InvokeAsync(kit, ListMyVisitsTool.ToolName, ana, new() { ["visit"] = bensVisit.Number });

        // Assert
        Assert.Equal("Ana Field", list.GetProperty("technician").GetString());
        Assert.Equal(1, list.GetProperty("count").GetInt32());
        Assert.Equal(visit.Number, list.GetProperty("visits")[0].GetProperty("visit").GetProperty("number").GetString());
        Assert.Equal(["EnRoute", "OnSite"], list.GetProperty("visits")[0].GetProperty("visit").GetProperty("nextStatuses").EnumerateArray().Select(status => status.GetString()));
        Assert.Equal(visit.Number, one.GetProperty("visit").GetProperty("number").GetString());
        Assert.Equal("co", one.GetProperty("workOrder").GetProperty("checklists")[0].GetProperty("questions")[0].GetProperty("id").GetString());
        Assert.StartsWith($"'{bensVisit.Number}' isn't one of your visits", someoneElses, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetMyVisitStatus_MovesTheTechniciansOwnVisit_AndRefusesAnotherPersonsOrAStepTheyCantTake()
    {
        // Arrange
        await using var kit = await DispatchKit.CreateAsync();
        var jobs = await JobsAsync(kit);
        var (workOrder, visit, bensOrder, bensVisit) = (jobs.AnasOrder, jobs.AnasVisit, jobs.BensOrder, jobs.BensVisit);
        var ana = Technician("Ana Field");

        // Act
        var enRoute = JsonElement.Parse(await InvokeAsync(kit, SetMyVisitStatusTool.ToolName, ana, new() { ["visit"] = visit.Number, ["status"] = "EnRoute", ["note"] = "On my way." }));
        var skipped = await InvokeAsync(kit, SetMyVisitStatusTool.ToolName, ana, new() { ["visit"] = visit.Number, ["status"] = "Paused" });
        var dispatcherOnly = await InvokeAsync(kit, SetMyVisitStatusTool.ToolName, ana, new() { ["visit"] = visit.Number, ["status"] = "Canceled" });
        var bens = await InvokeAsync(kit, SetMyVisitStatusTool.ToolName, ana, new() { ["visit"] = bensVisit.Number, ["status"] = "EnRoute" });
        var mine = Assert.Single(await kit.VisitsOfAsync(workOrder.ItemId));
        var his = Assert.Single(await kit.VisitsOfAsync(bensOrder.ItemId));

        // Assert
        Assert.Equal("Scheduled", enRoute.GetProperty("previousStatus").GetString());
        Assert.Equal("EnRoute", enRoute.GetProperty("status").GetString());
        Assert.StartsWith($"{visit.Number} was not moved:", skipped, StringComparison.Ordinal);
        Assert.Equal("The status must be EnRoute, OnSite, Paused, Completed or Incomplete.", dispatcherOnly);
        Assert.StartsWith($"'{bensVisit.Number}' isn't one of your visits", bens, StringComparison.Ordinal);
        Assert.Equal(VisitStatus.EnRoute, mine.Status);
        Assert.Equal(VisitStatus.Scheduled, his.Status);
    }

    [Fact]
    public async Task RecordMyVisitWork_AppliesEachChange_AndReportsTheOnesRefused()
    {
        // Arrange
        await using var kit = await DispatchKit.CreateAsync();
        var jobs = await JobsAsync(kit, order => order.Checklists =
        [
            new WorkOrderChecklist { Name = "Safety", Questions = [new ChecklistQuestion { Id = "pressure", Text = "Gas pressure", Kind = ChecklistQuestionKind.Number, Min = 15, Max = 25 }] },
        ]);
        var (workOrder, visit) = (jobs.AnasOrder, jobs.AnasVisit);
        var ana = Technician("Ana Field");

        // Act
        var result = JsonElement.Parse(await InvokeAsync(kit, RecordMyVisitWorkTool.ToolName, ana, new()
        {
            ["visit"] = visit.Number,
            ["answers"] = new object[] { new { checklist = 0, questionId = "pressure", value = "20" }, new { checklist = 0, questionId = "pressure", value = "99" } },
            ["note"] = "Replaced the igniter.",
            ["signedBy"] = "Pat Customer",
            ["followUp"] = "Fit the ordered valve",
        }));
        var nothing = await InvokeAsync(kit, RecordMyVisitWorkTool.ToolName, ana, new() { ["visit"] = visit.Number });
        var stored = await kit.WorkOrderAsync(workOrder.ItemId);
        var notes = await kit.WorkOrderNotesAsync(workOrder.ItemId);
        var changes = result.GetProperty("changes").EnumerateArray().ToList();

        // Assert
        Assert.Equal(5, changes.Count);
        Assert.True(changes[0].GetProperty("recorded").GetBoolean());
        Assert.False(changes[1].GetProperty("recorded").GetBoolean());
        Assert.False(string.IsNullOrEmpty(changes[1].GetProperty("reason").GetString()));
        Assert.Equal(4, result.GetProperty("recorded").GetInt32());
        Assert.Equal(1, result.GetProperty("refused").GetInt32());
        Assert.Equal("20", Assert.Single(stored.Checklists[0].Answers).Value);
        Assert.Equal("Pat Customer", Assert.Single(stored.Signatures).Name);
        Assert.Contains(notes, note => note.Text == "Replaced the igniter.");
        Assert.Contains(notes, note => note.Text.StartsWith("Follow-up WO-", StringComparison.Ordinal));
        Assert.Equal("Nothing was recorded: give answers, a note, partsUsed, signedBy or followUp.", nothing);
    }

    [Fact]
    public void Startups_RegisterTheThreeToolsAndTheMyVisitsAgent_OnTheFieldPageFeature()
    {
        // Act
        var services = new ServiceCollection();

        new MyVisitsAIToolsStartup(new PassThroughLocalizer<MyVisitsAIToolsStartup>()).ConfigureServices(services);
        new MyVisitsAIAgentStartup(new PassThroughLocalizer<MyVisitsAIAgentStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var agent = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[MyVisitsAIAgentStartup.AgentName];

        // Assert
        Assert.Equal([ListMyVisitsTool.ToolName, RecordMyVisitWorkTool.ToolName, SetMyVisitStatusTool.ToolName], tools.Keys.Order(StringComparer.Ordinal));
        Assert.All(tools.Values, tool =>
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.Equal("Field Service", tool.Category);
            Assert.True(tool.IsSelectable());
        });
        Assert.True(tools[SetMyVisitStatusTool.ToolName].RequiresApproval);
        Assert.False(tools[ListMyVisitsTool.ToolName].RequiresApproval);
        Assert.Equal([ListMyVisitsTool.ToolName, SetMyVisitStatusTool.ToolName, RecordMyVisitWorkTool.ToolName], agent.ToolNames);
        Assert.Equal("My Visits Agent", agent.DisplayText);

        foreach (var startup in new[] { typeof(MyVisitsAIToolsStartup), typeof(MyVisitsAIAgentStartup) })
        {
            Assert.Equal(DispatchConstants.Features.Mobile, startup.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single().FeatureName);
            Assert.Contains(AIFeatureIds.Agent, startup.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single().RequiredFeatureNames);
        }
    }

    private static ClaimsPrincipal Technician(string name)
        => CalendarTestHarness.User("user-" + name.ToLowerInvariant().Replace(' ', '-'), _portal);

    // Ana and Ben with published shifts, each with a visit at ten on the kit's Monday, seen early that morning.
    private static async Task<Jobs> JobsAsync(DispatchKit kit, Action<WorkOrder> configureAnas = null)
    {
        var ana = await kit.AddTechnicianAsync("Ana Field");
        var ben = await kit.AddTechnicianAsync("Ben Field");

        await kit.PublishShiftsAsync(ana, ben);

        var (anasOrder, anasVisit) = await kit.AddJobAsync("No heat", DispatchKit.Depot, configureAnas);
        var (bensOrder, bensVisit) = await kit.AddJobAsync("Leaking valve", DispatchKit.Depot);

        kit.Now = DispatchKit.Monday(7);
        Assert.True((await kit.AssignAsync(anasVisit, DispatchKit.Monday(10), ana)).Succeeded);
        Assert.True((await kit.AssignAsync(bensVisit, DispatchKit.Monday(10), ben)).Succeeded);

        return new Jobs(anasOrder, Assert.Single(await kit.VisitsOfAsync(anasOrder.ItemId)), bensOrder, Assert.Single(await kit.VisitsOfAsync(bensOrder.ItemId)));
    }

    private static Task<string> InvokeAsync(DispatchKit kit, string toolName, ClaimsPrincipal user, Dictionary<string, object> arguments)
        => kit.Harness.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };

            AIFunction tool = toolName switch
            {
                ListMyVisitsTool.ToolName => new ListMyVisitsTool(),
                SetMyVisitStatusTool.ToolName => new SetMyVisitStatusTool(),
                RecordMyVisitWorkTool.ToolName => new RecordMyVisitWorkTool(),
                _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
            };

            var result = await tool.InvokeAsync(new AIFunctionArguments(arguments.ToDictionary(pair => pair.Key, pair => (object)JsonSerializer.SerializeToElement(pair.Value))) { Services = services });

            return result?.ToString();
        });

    private sealed record Jobs(WorkOrder AnasOrder, ServiceVisit AnasVisit, WorkOrder BensOrder, ServiceVisit BensVisit);

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
