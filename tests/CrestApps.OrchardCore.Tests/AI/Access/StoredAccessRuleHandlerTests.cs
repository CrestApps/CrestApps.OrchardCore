using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Security.Permissions;
using A2AStartup = CrestApps.OrchardCore.AI.A2A.Startup;
using McpClientStartup = CrestApps.OrchardCore.AI.Mcp.Startup;
using McpServerStartup = CrestApps.OrchardCore.AI.Mcp.McpServerStartup;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// An access rule that can't be read, such as one imported with a mistyped caller, is refused where it comes in, and a
/// record that has one is closed: it neither lets anyone in nor breaks the permissions of the site.
/// </summary>
public sealed class StoredAccessRuleHandlerTests
{
    [Fact]
    public async Task ARecordThatBringsAnUnreadableRule_IsClosed_AndDoesNotValidate()
    {
        // Arrange: a recipe updates and saves an agent it finds, and validates it after.
        var handler = Handler<AIProfile, AIAgentAccessMetadata>();
        var agent = Agent("""{"Callers":"Everyone"}""");

        // Act
        await handler.UpdatingAsync(new UpdatingContext<AIProfile>(agent, null), TestContext.Current.CancellationToken);
        var validating = new ValidatingContext<AIProfile>(agent);
        await handler.ValidatingAsync(validating, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(agent.TryGet<AIAgentAccessMetadata>(out var rule));
        Assert.Equal(AIToolCallers.Default, rule.Callers);
        Assert.False(validating.Result.Succeeded);
        Assert.Contains(nameof(AIAgentAccessMetadata), Assert.Single(validating.Result.Errors).ErrorMessage, StringComparison.Ordinal);

        // The rule put right is accepted.
        agent.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.SignedInUsers });
        await handler.UpdatingAsync(new UpdatingContext<AIProfile>(agent, null), TestContext.Current.CancellationToken);
        var corrected = new ValidatingContext<AIProfile>(agent);
        await handler.ValidatingAsync(corrected, TestContext.Current.CancellationToken);
        Assert.True(corrected.Result.Succeeded);
    }

    [Fact]
    public async Task ANewRecordWithAnUnreadableRule_DoesNotValidate_AndIsClosedWhenItIsSavedAnyway()
    {
        // Arrange
        var handler = Handler<AIProfile, AIAgentAccessMetadata>();
        var agent = Agent("""{"Callers":["Anyone"]}""");

        // Act
        var validating = new ValidatingContext<AIProfile>(agent);
        await handler.ValidatingAsync(validating, TestContext.Current.CancellationToken);
        await handler.CreatingAsync(new CreatingContext<AIProfile>(agent), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(validating.Result.Succeeded);
        Assert.Equal(AIToolCallers.Default, agent.GetOrCreate<AIAgentAccessMetadata>().Callers);
    }

    [Fact]
    public async Task ALoadedToolWithAnUnreadableRule_CountsAsTheMostDangerousKind()
    {
        // Arrange
        var handler = Handler<AIToolInstance, AIToolInstanceAccessMetadata>();
        var instance = new AIToolInstance { ItemId = "t1", Name = "crm" };
        SetRaw(instance, nameof(AIToolInstanceAccessMetadata), """{"Callers":"Anyone","Kind":"Harmless"}""");

        // Act
        await handler.LoadedAsync(new LoadedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(instance.TryGet<AIToolInstanceAccessMetadata>(out var rule));
        Assert.Equal(AIToolCallers.Default, rule.Callers);
        Assert.Equal(AIToolKind.Security, rule.Kind);
        Assert.True(rule.RequiresApproval);
    }

    [Fact]
    public async Task ARuleThatCanBeRead_AndNone_AreLeftAlone()
    {
        // Arrange
        var handler = Handler<AIProfile, AIAgentAccessMetadata>();
        var agent = Agent("""{"Callers":"Anyone"}""");
        var plain = new AIProfile { ItemId = "a2", Name = "plain" };

        // Act
        await handler.LoadedAsync(new LoadedContext<AIProfile>(agent), TestContext.Current.CancellationToken);
        await handler.LoadedAsync(new LoadedContext<AIProfile>(plain), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AIToolCallers.Anyone, agent.GetOrCreate<AIAgentAccessMetadata>().Callers);
        Assert.False(plain.TryGet<AIAgentAccessMetadata>(out _));
    }

    /// <summary>
    /// Verifies that one bad agent leaves every other permission of the site in place: the roles page, and each check of a
    /// permission by its name, read them all.
    /// </summary>
    [Fact]
    public async Task ABadAgent_KeepsItsOwnPermission_AndDoesNotBreakTheOthers()
    {
        // Arrange: read from the catalog, so no handler has closed it.
        var manager = new Mock<IAIProfileManager>();
        manager
            .Setup(m => m.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Agent("""{"Callers":"Everyone"}"""), new AIProfile { ItemId = "a2", Name = "helper", DisplayText = "Helper", Type = AIProfileType.Agent }]);

        // Act
        var permissions = (await new AIAgentPermissionProvider(manager.Object, NullLogger<AIAgentPermissionProvider>.Instance).GetPermissionsAsync()).Select(permission => permission.Name).ToArray();

        // Assert
        Assert.Contains(AIPermissions.CreateAIAgentPermission("report-agent").Name, permissions);
        Assert.Contains(AIPermissions.CreateAIAgentPermission("helper").Name, permissions);
    }

    [Fact]
    public async Task ABadConnectionPromptOrResource_KeepsItsOwnPermission()
    {
        // Arrange
        var a2a = new InMemoryCatalog<A2AConnection>();
        a2a.Entries.Add(WithBadRule(new A2AConnection { ItemId = "a2a-1", DisplayText = "Partner" }, nameof(A2AConnectionAccessMetadata)));
        var mcp = new InMemoryCatalog<McpConnection>();
        mcp.Entries.Add(WithBadRule(new McpConnection { ItemId = "mcp-1", DisplayText = "Files" }, nameof(McpConnectionAccessMetadata)));
        var prompts = new InMemoryCatalog<McpPrompt>();
        prompts.Entries.Add(WithBadRule(new McpPrompt { ItemId = "prompt-1", Name = "greet" }, nameof(McpCapabilityAccessMetadata)));
        var resources = new InMemoryCatalog<McpResource>();
        resources.Entries.Add(WithBadRule(new McpResource { ItemId = "resource-1", DisplayText = "Prices" }, nameof(McpCapabilityAccessMetadata)));

        // Act
        var permissions = new List<Permission>();
        permissions.AddRange(await new A2AConnectionAccessPermissionsProvider(a2a, NullLogger<A2AConnectionAccessPermissionsProvider>.Instance).GetPermissionsAsync());
        permissions.AddRange(await new McpConnectionAccessPermissionsProvider(mcp, NullLogger<McpConnectionAccessPermissionsProvider>.Instance).GetPermissionsAsync());
        permissions.AddRange(await new McpCapabilityAccessPermissionsProvider(prompts, resources, NullLogger<McpCapabilityAccessPermissionsProvider>.Instance).GetPermissionsAsync());

        // Assert
        Assert.All(["a2a-1", "mcp-1", "prompt-1", "resource-1"], id => Assert.Contains(permissions, permission => permission.Name.EndsWith(id, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Verifies that each kind of record with an access rule has the handler that closes it: a kind without it would be the
    /// one an import can break.
    /// </summary>
    [Fact]
    public void EveryRecordWithARule_HasTheHandler()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();

        // Act
        services.AddAICoreServices();
        new McpClientStartup(new PassThroughStringLocalizer<McpClientStartup>()).ConfigureServices(services);
        new McpServerStartup(new ShellConfiguration(), new PassThroughStringLocalizer<McpServerStartup>()).ConfigureServices(services);
        new A2AStartup().ConfigureServices(services);

        // Assert
        Assert.All(
            [
                typeof(StoredAccessRuleHandler<AIProfile, AIAgentAccessMetadata>),
                typeof(StoredAccessRuleHandler<AIToolInstance, AIToolInstanceAccessMetadata>),
                typeof(StoredAccessRuleHandler<McpConnection, McpConnectionAccessMetadata>),
                typeof(StoredAccessRuleHandler<McpPrompt, McpCapabilityAccessMetadata>),
                typeof(StoredAccessRuleHandler<McpResource, McpCapabilityAccessMetadata>),
                typeof(StoredAccessRuleHandler<A2AConnection, A2AConnectionAccessMetadata>),
            ],
            handler => Assert.Contains(services, service => !service.IsKeyedService && service.ImplementationType == handler));
    }

    [Fact]
    public async Task TheProfileCheck_RefusesARuleItCantRead_InsteadOfFailing()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create());
        var errors = new Dictionary<string, string[]>();
        var bad = Agent("""{"Callers":"Everyone"}""");
        var good = Agent("""{"Callers":"Default"}""");

        // Act
        await check.CheckAsync(new AIProfileCapabilityAccessContext(good, bad, new(), errors), TestContext.Current.CancellationToken);
        var refused = errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey);
        errors.Clear();
        await check.CheckAsync(new AIProfileCapabilityAccessContext(bad, good, new(), errors), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(refused);
        Assert.Empty(errors);
    }

    private static StoredAccessRuleHandler<TRecord, TRule> Handler<TRecord, TRule>()
        where TRecord : CatalogItem
        where TRule : AIToolCallerSettings, new()
        => new(NullLogger<StoredAccessRuleHandler<TRecord, TRule>>.Instance, new PassThroughStringLocalizer<StoredAccessRuleHandler<TRecord, TRule>>());

    private static AIProfile Agent(string rule)
    {
        var agent = new AIProfile { ItemId = "a1", Name = "report-agent", DisplayText = "Report agent", Type = AIProfileType.Agent };
        SetRaw(agent, nameof(AIAgentAccessMetadata), rule);

        return agent;
    }

    private static T WithBadRule<T>(T record, string rule)
        where T : ExtensibleEntity
    {
        SetRaw(record, rule, """{"Callers":"Everyone"}""");

        return record;
    }

    private static void SetRaw(ExtensibleEntity entity, string name, string json)
        => entity.Properties[name] = JsonSerializer.Deserialize<JsonElement>(json);
}
