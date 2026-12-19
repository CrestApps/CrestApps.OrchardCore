using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.Tests.AI.ServiceIdentity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Workflows.Models;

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
        var harness = CreateHarness();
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
    }

    [Fact]
    public async Task CloneWorkflowType_KeepsOnlyTheRolesTheUserMayChoose_AndSaysWhichNowRunAsAVisitor()
    {
        // Arrange
        var harness = CreateHarness();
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
    }

    private static WorkflowToolHarness CreateHarness()
        => new()
        {
            IncludeAITask = true,
            Authorize = (permission, _) => permission.Name != AIServiceIdentityTests.ManageOrders.Name,
            ConfigureServices = services => services
                .AddSingleton(AIServiceIdentityTests.CreateRoleService())
                .AddSingleton(AIServiceIdentityTests.CreatePermissionService())
                .AddScoped<AIServiceIdentityRoles>(),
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
