using CrestApps.OrchardCore.AI.Agent.DataPipelines;
using CrestApps.OrchardCore.AI.Agent.SharedLinks;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.Agent.DataPipelines;

/// <summary>
/// Every data pipeline and shared link tool runs for whoever can chat with the profile: an anonymous visitor and a
/// signed-in caller who holds no permission get the same work done as anybody else, since the tools check no permission
/// themselves.
/// </summary>
public sealed class DataPipelineToolCallerTests
{
    public static TheoryData<string> Tools => new()
    {
        ListDataPipelineStepTypesTool.TheName,
        ListSharedLinksTool.TheName,
        RevokeSharedLinkTool.TheName,
        DeleteSharedLinkTool.TheName,
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_DoesTheWork(string toolName)
    {
        // Arrange
        var harness = new DataPipelineToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        AssertWorkDone(toolName, harness, result);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_DoesTheWork(string toolName)
    {
        // Arrange
        var harness = new DataPipelineToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        AssertWorkDone(toolName, harness, result);
    }

    private static void AssertWorkDone(string toolName, DataPipelineToolHarness harness, string result)
    {
        switch (toolName)
        {
            case ListDataPipelineStepTypesTool.TheName:
            case ListSharedLinksTool.TheName:
                Assert.Equal(2, AgentToolTestContext.ReadJson(result).GetProperty("total").GetInt32());
                break;
            case RevokeSharedLinkTool.TheName:
                Assert.Equal(["link-finance"], harness.SharedLinks.Revoked);
                break;
            case DeleteSharedLinkTool.TheName:
                Assert.Equal(["link-finance"], harness.SharedLinks.Deleted);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null);
        }
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
    {
        return toolName switch
        {
            ListDataPipelineStepTypesTool.TheName => (new ListDataPipelineStepTypesTool(), []),
            ListSharedLinksTool.TheName => (new ListSharedLinksTool(), []),
            RevokeSharedLinkTool.TheName => (new RevokeSharedLinkTool(), new() { ["linkId"] = "link-finance" }),
            DeleteSharedLinkTool.TheName => (new DeleteSharedLinkTool(), new() { ["linkId"] = "link-finance" }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
    }
}
