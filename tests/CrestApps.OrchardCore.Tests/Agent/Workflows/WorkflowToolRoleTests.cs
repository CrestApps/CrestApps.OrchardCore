using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.Tests.AI.ServiceIdentity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.Agent.Workflows;

/// <summary>
/// The workflow tools let an AI task run its tools as a role only when the user may choose that role: holding every
/// permission of it. The user here holds everything but "ManageOrders", so "Notifier" may be chosen and "Support" may not.
/// </summary>
public sealed class WorkflowToolRoleTests
{
    [Theory]
    [InlineData("Support", false)]
    [InlineData("Notifier", true)]
    [InlineData(null, true)]
    public async Task EditWorkflowDraft_SavesAnAITaskRole_OnlyWhenTheUserMayChooseIt(string roleName, bool saved)
    {
        // Arrange
        var changes = new List<AIToolAccessChangeRecord>();
        var harness = CreateHarness(changes);
        using var services = harness.Build();
        var count = harness.Types.Count;
        var properties = new JsonObject { ["ProfileId"] = "p1" };

        if (roleName is not null)
        {
            properties[AIServiceIdentityWorkflows.RoleNameProperty] = roleName;
        }

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new EditWorkflowDraftTool(), services, new()
        {
            ["name"] = "Summarize new posts",
            ["operations"] = new JsonArray
            {
                new JsonObject { ["op"] = "addActivity", ["alias"] = "start", ["activity"] = "ContentPublishedEvent", ["isStart"] = true },
                new JsonObject { ["op"] = "addActivity", ["alias"] = "summarize", ["activity"] = "AICompletionFromProfileTask", ["properties"] = properties },
                new JsonObject { ["op"] = "connect", ["source"] = "start", ["outcome"] = "Done", ["destination"] = "summarize" },
            },
        });

        // Assert
        Assert.Equal(saved, harness.Types.Count > count);

        if (!saved)
        {
            Assert.Contains("'Support'", result, StringComparison.Ordinal);
        }

        // A role the user may choose is recorded, as the workflow designer records it.
        Assert.Equal(saved && roleName is not null ? [$"\"{roleName}\""] : [], changes.Select(change => change.After));
    }

    [Fact]
    public async Task CloneWorkflowType_KeepsOnlyTheRolesTheUserMayChoose_AndSaysWhichNowRunAsAVisitor()
    {
        // Arrange
        var changes = new List<AIToolAccessChangeRecord>();
        var harness = CreateHarness(changes);
        harness.AddWorkflowType(new WorkflowType
        {
            WorkflowTypeId = "ai-follow-up",
            Name = "AI follow-up",
            IsEnabled = true,
            Activities =
            [
                new ActivityRecord { ActivityId = "start", Name = "StartedByWorkflowEvent", IsStart = true },
                AITask("locked", "Support"),
                AITask("open", "Notifier"),
            ],
        });
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CloneWorkflowTypeTool(), services, new() { ["workflowTypeId"] = "ai-follow-up" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var copy = harness.Types[json.GetProperty("workflowTypeId").GetString()];
        var original = harness.Types["ai-follow-up"];

        Assert.False(copy.Activities.Single(activity => activity.ActivityId == "locked").Properties.ContainsKey(AIServiceIdentityWorkflows.RoleNameProperty));
        Assert.Equal("Notifier", copy.Activities.Single(activity => activity.ActivityId == "open").Properties[AIServiceIdentityWorkflows.RoleNameProperty]?.GetValue<string>());
        Assert.Equal("Support", original.Activities.Single(activity => activity.ActivityId == "locked").Properties[AIServiceIdentityWorkflows.RoleNameProperty]?.GetValue<string>());
        Assert.Contains("'Support'", json.GetProperty("aiTasksNowRunAsVisitor").GetString(), StringComparison.Ordinal);

        var change = Assert.Single(changes);
        Assert.Equal(AIWorkflowTaskAccessChanges.ResourceType, change.ResourceType);
        Assert.Equal($"{copy.WorkflowTypeId}/open", change.ResourceId);
        Assert.Equal($"{copy.Name}: AICompletionFromProfileTask", change.ResourceName);
        Assert.Equal(AIWorkflowTaskAccessChanges.ToolRole, change.Setting);
        Assert.Equal("\"Notifier\"", change.After);
    }

    /// <summary>
    /// Verifies that a role named in another case, which Orchard Core runs the task as, is checked as the usual name is.
    /// </summary>
    [Fact]
    public async Task ARoleNamedInAnotherCase_IsRefusedInADraft_AndLeftOutOfACopy()
    {
        // Arrange
        var changes = new List<AIToolAccessChangeRecord>();
        var harness = CreateHarness(changes);
        harness.AddWorkflowType(new WorkflowType
        {
            WorkflowTypeId = "ai-follow-up",
            Name = "AI follow-up",
            Activities =
            [
                new ActivityRecord { ActivityId = "start", Name = "StartedByWorkflowEvent", IsStart = true },
                new ActivityRecord { ActivityId = "locked", Name = "AICompletionFromProfileTask", Properties = new JsonObject { ["ProfileId"] = "p1", ["runToolsAsRoleName"] = "Support" } },
            ],
        });
        using var services = harness.Build();
        var count = harness.Types.Count;

        // Act
        var draft = await AgentToolTestContext.InvokeAsync(new EditWorkflowDraftTool(), services, new()
        {
            ["name"] = "Summarize new posts",
            ["operations"] = new JsonArray
            {
                new JsonObject { ["op"] = "addActivity", ["alias"] = "start", ["activity"] = "ContentPublishedEvent", ["isStart"] = true },
                new JsonObject { ["op"] = "addActivity", ["alias"] = "summarize", ["activity"] = "AICompletionFromProfileTask", ["properties"] = new JsonObject { ["ProfileId"] = "p1", ["runToolsAsRoleName"] = "Support" } },
                new JsonObject { ["op"] = "connect", ["source"] = "start", ["outcome"] = "Done", ["destination"] = "summarize" },
            },
        });
        var saved = harness.Types.Count;
        var clone = await AgentToolTestContext.InvokeAsync(new CloneWorkflowTypeTool(), services, new() { ["workflowTypeId"] = "ai-follow-up" });

        // Assert
        Assert.Contains("'Support'", draft, StringComparison.Ordinal);
        Assert.Equal(count, saved);

        var json = AgentToolTestContext.ReadJson(clone);
        var copy = harness.Types[json.GetProperty("workflowTypeId").GetString()];
        Assert.DoesNotContain(copy.Activities.Single(activity => activity.ActivityId == "locked").Properties, property => string.Equals(property.Key, AIServiceIdentityWorkflows.RoleNameProperty, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("'Support'", json.GetProperty("aiTasksNowRunAsVisitor").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that a role changed in the workflow designer is recorded with the workflow and the task its address names,
    /// once the save is known, and that saving the same role records nothing.
    /// </summary>
    [Theory]
    [InlineData("Notifier", 1)]
    [InlineData("Support", 0)]
    public async Task TheDesigner_RecordsAChangedRole_WithItsWorkflowAndTask(string roleName, int expected)
    {
        // Arrange
        var changes = new List<AIToolAccessChangeRecord>();
        var store = new Mock<IWorkflowTypeStore>();
        store.Setup(s => s.GetAsync(7)).ReturnsAsync(new WorkflowType { WorkflowTypeId = "ai-follow-up", Name = "AI follow-up" });
        var accessor = new HttpContextAccessor();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHttpContextAccessor>(accessor)
            .AddSingleton(CreateSink(changes))
            .AddScoped<AIToolAccessChangeRecorder>()
            .AddSingleton(store.Object)
            .BuildServiceProvider();
        accessor.HttpContext = new DefaultHttpContext { RequestServices = services };
        accessor.HttpContext.Request.QueryString = new QueryString("?workflowTypeId=7&activityId=summarize");

        // Act
        await AIWorkflowTaskAccessChanges.RecordEditAsync(accessor, "AICompletionFromProfileTask", "Support", roleName, new ModelStateDictionary());
        await AIToolAccessSettingsChanges.FlushAsync(accessor.HttpContext, saved: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, changes.Count);

        if (expected == 1)
        {
            Assert.Equal("ai-follow-up/summarize", changes[0].ResourceId);
            Assert.Equal("AI follow-up: AICompletionFromProfileTask", changes[0].ResourceName);
            Assert.Equal("\"Support\"", changes[0].Before);
            Assert.Equal("\"Notifier\"", changes[0].After);
        }
    }

    private static IAIToolAccessChangeSink CreateSink(List<AIToolAccessChangeRecord> changes)
    {
        var sink = new Mock<IAIToolAccessChangeSink>();
        sink.Setup(s => s.RecordAsync(It.IsAny<AIToolAccessChangeRecord>(), It.IsAny<CancellationToken>()))
            .Callback((AIToolAccessChangeRecord change, CancellationToken _) => changes.Add(change))
            .Returns(Task.CompletedTask);

        return sink.Object;
    }

    private static WorkflowToolHarness CreateHarness(List<AIToolAccessChangeRecord> changes)
        => new()
        {
            IncludeAITask = true,
            Authorize = (permission, _) => permission.Name != AIServiceIdentityTests.ManageOrders.Name,
            ConfigureServices = services => services
                .AddSingleton(AIServiceIdentityTests.CreateRoleService())
                .AddSingleton(AIServiceIdentityTests.CreatePermissionService())
                .AddScoped<AIServiceIdentityRoles>()
                .AddSingleton(CreateSink(changes))
                .AddScoped<AIToolAccessChangeRecorder>(),
        };

    private static ActivityRecord AITask(string activityId, string roleName)
        => new()
        {
            ActivityId = activityId,
            Name = "AICompletionFromProfileTask",
            Properties = new JsonObject
            {
                ["ProfileId"] = "p1",
                [AIServiceIdentityWorkflows.RoleNameProperty] = roleName,
            },
        };
}
