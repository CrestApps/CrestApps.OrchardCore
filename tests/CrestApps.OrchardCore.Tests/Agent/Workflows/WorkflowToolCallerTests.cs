using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent.Workflows;

/// <summary>
/// The workflow tools check no permission: whoever can chat with the profile may run them, a visitor who is not signed
/// in and a signed-in caller who holds no permission alike.
/// </summary>
public sealed class WorkflowToolCallerTests
{
    public static TheoryData<string> Tools => new()
    {
        GetWorkflowActivityTool.TheName,
        EditWorkflowDraftTool.TheName,
        ListWorkflowTypeVersionsTool.TheName,
        CloneWorkflowTypeTool.TheName,
        SetWorkflowTypeEnabledTool.TheName,
        DeleteWorkflowTypeTool.TheName,
        ListWorkflowInstancesTool.TheName,
        GetWorkflowInstanceTool.TheName,
        RunWorkflowTypeTool.TheName,
        RerunWorkflowInstancesTool.TheName,
        CancelWorkflowInstancesTool.TheName,
        DeleteWorkflowInstancesTool.TheName,
        TriggerWorkflowSignalTool.TheName,
        CompleteWorkflowUserTaskTool.TheName,
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = new WorkflowToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = new WorkflowToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task RerunWorkflowInstances_Retry_WhenTheCallerHoldsNoPermission_RetriesTheInstance()
    {
        // Arrange
        var harness = new WorkflowToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(RerunWorkflowInstancesTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.NotEmpty(harness.Retried);
    }

    [Fact]
    public async Task DeleteWorkflowType_WhenNobodyIsSignedIn_DeletesTheType()
    {
        // Arrange
        var harness = new WorkflowToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(DeleteWorkflowTypeTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.NotEmpty(harness.DeletedTypes);
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
        => toolName switch
        {
            GetWorkflowActivityTool.TheName => (new GetWorkflowActivityTool(), new() { ["names"] = new[] { "NotifyTask" } }),
            EditWorkflowDraftTool.TheName => (new EditWorkflowDraftTool(), new()
            {
                ["name"] = "New workflow",
                ["operations"] = JsonNode.Parse("""[ { "op": "addActivity", "alias": "start", "activity": "ContentPublishedEvent", "isStart": true } ]"""),
            }),
            ListWorkflowTypeVersionsTool.TheName => (new ListWorkflowTypeVersionsTool(), new() { ["workflowTypeId"] = WorkflowToolHarness.OrderWorkflowTypeId }),
            CloneWorkflowTypeTool.TheName => (new CloneWorkflowTypeTool(), new() { ["workflowTypeId"] = WorkflowToolHarness.OrderWorkflowTypeId }),
            SetWorkflowTypeEnabledTool.TheName => (new SetWorkflowTypeEnabledTool(), new() { ["workflowTypeId"] = WorkflowToolHarness.OrderWorkflowTypeId, ["enabled"] = false }),
            DeleteWorkflowTypeTool.TheName => (new DeleteWorkflowTypeTool(), new() { ["workflowTypeIds"] = new[] { WorkflowToolHarness.OrderWorkflowTypeId } }),
            ListWorkflowInstancesTool.TheName => (new ListWorkflowInstancesTool(), []),
            GetWorkflowInstanceTool.TheName => (new GetWorkflowInstanceTool(), new() { ["instanceId"] = "4812" }),
            RunWorkflowTypeTool.TheName => (new RunWorkflowTypeTool(), new() { ["workflowTypeId"] = WorkflowToolHarness.ManualWorkflowTypeId }),
            RerunWorkflowInstancesTool.TheName => (new RerunWorkflowInstancesTool(), new() { ["mode"] = "retry", ["instanceIds"] = JsonNode.Parse("[4812]") }),
            CancelWorkflowInstancesTool.TheName => (new CancelWorkflowInstancesTool(), new() { ["instanceIds"] = JsonNode.Parse("[4813]") }),
            DeleteWorkflowInstancesTool.TheName => (new DeleteWorkflowInstancesTool(), new() { ["instanceIds"] = JsonNode.Parse("[4813]") }),
            TriggerWorkflowSignalTool.TheName => (new TriggerWorkflowSignalTool(), new() { ["signal"] = "Approved", ["instanceId"] = "4813" }),
            CompleteWorkflowUserTaskTool.TheName => (new CompleteWorkflowUserTaskTool(), new() { ["contentItemId"] = "article-1", ["action"] = "Approve" }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
}
