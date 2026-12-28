using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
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
    [InlineData("signed_in", null, true)]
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
    [InlineData("signed_in", false)]
    public async Task Nobody_MayOnlyPickAToolAnyoneMayCall(string toolName, bool expected)
    {
        // Act & Assert
        Assert.Equal(expected, await CreateEvaluator("AccessAnyAITool").IsAuthorizedAsync(user: null, toolName));
    }

    [Theory]
    [InlineData("signed_in", false)]
    [InlineData("permission", true)]
    public async Task AnApiKey_MayPickOnlyWhatItsPermissionsAllow_NotWhatIsForPeople(string toolName, bool expected)
    {
        // Arrange: an API key is authenticated, but it is a service, not a signed-in person.
        var key = new ClaimsPrincipal(new ClaimsIdentity([new Claim("crestapps_api_key", "key-1")], "AIApiKey"));

        // Act & Assert
        Assert.Equal(expected, await CreateEvaluator("ManageTestOrders").IsAuthorizedAsync(key, toolName));
    }

    [Theory]
    [InlineData(AIToolCallers.Default, "own", true)]
    [InlineData(AIToolCallers.Default, "ManageTestOrders", false)]
    [InlineData(AIToolCallers.Permissions, "ManageTestOrders", true)]
    [InlineData(AIToolCallers.Permissions, "own", false)]
    [InlineData(AIToolCallers.Permissions, "AccessAnyAITool", true)]
    [InlineData(AIToolCallers.SignedInUsers, null, true)]
    public async Task AUser_MayPickAToolInstance_ByItsOwnRule(AIToolCallers callers, string held, bool expected)
    {
        // Arrange: the instance's own permission is only the fallback of its rule; a rule that names a permission uses that one.
        var instance = new AIToolInstance { ItemId = "i1", Name = "docs", Source = "docs-source" };
        instance.Put(new AIToolInstanceAccessMetadata
        {
            Callers = callers,
            Permissions = callers == AIToolCallers.Permissions ? [_manageOrders.Name] : [],
        });

        // "own" stands for the instance's own permission, named after its function name.
        if (held == "own")
        {
            held = AIPermissions.CreateAIToolPermission(instance.GetFunctionName()).Name;
        }

        // Act
        var actual = await CreateEvaluator(held, instance).IsAuthorizedAsync(new ClaimsPrincipal(new ClaimsIdentity("test")), instance.GetFunctionName());

        // Assert
        Assert.Equal(expected, actual);
    }

    private static OrchardCoreAIToolAccessEvaluator CreateEvaluator(string held, params AIToolInstance[] instances)
    {
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => permission.Name == held);

        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(service => service.FindByNameAsync(_manageOrders.Name)).ReturnsAsync(_manageOrders);
        services.AddSingleton(permissionService.Object);
        services.AddSingleton<IAIToolPermissionResolver, OrchardCoreAIToolPermissionResolver>();
        services.Configure<AIOptions>(options => options.AddToolInstanceSource("docs-source", entry => entry.Access = new AIToolInstanceSourceAccess
        {
            MinimumKind = AIToolKind.Read,
            AllowsAnyone = true,
        }));

        var catalog = new Mock<ISourceCatalog<AIToolInstance>>();
        catalog.Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(instances);

        services.AddCoreAITool<TestTool>("safe").AnonymousSafe();
        services.AddCoreAITool<TestTool>("safe_with_approval").AsExternal().AnonymousSafe();
        services.AddCoreAITool<TestTool>("permission").RequirePermission(_manageOrders);
        services.AddCoreAITool<TestTool>("policy").RequirePolicy<OrderPolicy>();
        services.AddCoreAITool<TestTool>("unnamed_policy").RequirePolicy<UnnamedPolicy>();
        services.AddCoreAITool<TestTool>("signed_in").RequireSignedInUser();
        services.AddCoreAITool<TestTool>("none");

        var provider = services.BuildServiceProvider();

        return new OrchardCoreAIToolAccessEvaluator(
            provider.GetRequiredService<IAuthorizationService>(),
            new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance),
            provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>(),
            [catalog.Object],
            provider.GetRequiredService<IOptions<AIOptions>>());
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
