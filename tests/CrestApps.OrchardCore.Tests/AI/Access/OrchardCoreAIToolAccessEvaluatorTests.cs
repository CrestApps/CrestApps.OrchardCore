using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Who may pick a tool on a profile, a chat interaction, the MCP server or WebMCP follows the rule of the tool.
/// </summary>
public sealed class OrchardCoreAIToolAccessEvaluatorTests
{
    private static readonly Permission _manageOrders = new("ManageTestOrders");

    [Theory]
    [InlineData("safe", null, true)]
    [InlineData("permission", null, false)]
    [InlineData("permission", "ManageTestOrders", true)]
    [InlineData("permission", "AccessAnyAITool", true)]
    [InlineData("permission", "AccessAITool", false)]
    [InlineData("policy", null, false)]
    [InlineData("policy", "ManageTestOrders", true)]
    [InlineData("policy", "AccessAnyAITool", true)]
    [InlineData("unnamed_policy", "ManageTestOrders", false)]
    [InlineData("unnamed_policy", "AccessAnyAITool", true)]
    [InlineData("none", "ManageTestOrders", false)]
    [InlineData("none", "AccessAITool", true)]
    [InlineData("a_tool_instance", "AccessAITool", true)]
    [InlineData("a_tool_instance", "ManageTestOrders", false)]
    [InlineData("safe_with_approval", null, false)]
    [InlineData("safe_with_approval", "AccessAITool", true)]
    [InlineData("safe_with_approval", "AccessAnyAITool", true)]
    public async Task AUser_MayPickATool_TheyMayCall(string toolName, string held, bool expected)
    {
        // Act
        var actual = await CreateEvaluator(held).IsAuthorizedAsync(new ClaimsPrincipal(new ClaimsIdentity("test")), toolName);

        // Assert
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("safe", true)]
    [InlineData("safe_with_approval", false)]
    [InlineData("permission", false)]
    [InlineData("policy", false)]
    public async Task Nobody_MayOnlyPickAToolAnyoneMayCall(string toolName, bool expected)
    {
        // Act & Assert
        Assert.Equal(expected, await CreateEvaluator("AccessAnyAITool").IsAuthorizedAsync(user: null, toolName));
    }

    private static OrchardCoreAIToolAccessEvaluator CreateEvaluator(string held)
    {
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => permission.Name == held);

        services.AddCoreAITool<TestTool>("safe").AnonymousSafe();
        services.AddCoreAITool<TestTool>("safe_with_approval").AsExternal().AnonymousSafe();
        services.AddCoreAITool<TestTool>("permission").RequirePermission(_manageOrders);
        services.AddCoreAITool<TestTool>("policy").RequirePolicy<OrderPolicy>();
        services.AddCoreAITool<TestTool>("unnamed_policy").RequirePolicy<UnnamedPolicy>();
        services.AddCoreAITool<TestTool>("none");

        var provider = services.BuildServiceProvider();

        return new OrchardCoreAIToolAccessEvaluator(
            provider.GetRequiredService<IAuthorizationService>(),
            provider,
            provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>());
    }

    private sealed class OrderPolicy : AIToolPermissionPolicy
    {
        public OrderPolicy(IAuthorizationService authorizationService)
            : base(authorizationService)
        {
        }

        public override Permission Permission => _manageOrders;

        public override ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Picking a tool must not run its policy.");
    }

    private sealed class UnnamedPolicy : IAIToolAccessPolicy
    {
        public ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Picking a tool must not run its policy.");
    }

    private sealed class TestTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>("ran");
    }
}
