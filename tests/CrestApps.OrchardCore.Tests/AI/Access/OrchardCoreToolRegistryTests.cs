using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Communications;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Agents;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The registry every model reads its tools from: a tool that publishes asks the person in the chat first, and the tool
/// that can only text the customer of the conversation does not, because nobody is there to ask.
/// </summary>
public sealed class OrchardCoreToolRegistryTests
{
    [Theory]
    [InlineData("user", true)]
    [InlineData("visitor", true)]
    [InlineData("service", false)]
    public async Task AToolThatPublishes_AsksAPerson_AndNotAService(string caller, bool asks)
    {
        // Arrange
        await using var services = CreateServices(caller);
        var original = Entry(CreateOrUpdateContentTool.TheName, AIToolKind.Write);

        // Act
        var all = Assert.Single(await Registry(services, original).GetAllAsync(new AICompletionContext(), TestContext.Current.CancellationToken));
        var found = Assert.Single(await Registry(services, original).SearchAsync("save", 5, new AICompletionContext(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(asks, all.RequiresApproval);
        Assert.Equal(asks, found.RequiresApproval);

        // The registry's own entry is read by the rest of the request, and a profile may still turn the question off.
        Assert.False(original.RequiresApproval);
        Assert.Null(all.ApprovalFloor);
        Assert.Equal(AIToolKind.Write, all.Kind);
        Assert.Same(original.AccessSubject, all.AccessSubject);
    }

    [Fact]
    public async Task AnotherToolThatWrites_AndARemoteToolWithTheSameName_AreLeftAsTheyAre()
    {
        // Arrange
        await using var services = CreateServices("user");
        var draft = Entry("localizeContentItem", AIToolKind.Write);
        var remote = Entry(CreateOrUpdateContentTool.TheName, AIToolKind.Write);
        remote.AccessSubject = null;

        // Act
        var entries = await Registry(services, draft, remote).GetAllAsync(new AICompletionContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(draft, entries[0]);
        Assert.Same(remote, entries[1]);
    }

    [Theory]
    [InlineData("visitor", AIConversationChannels.Phone, "+17025550100", false)]
    [InlineData("visitor", AIConversationChannels.Sms, "+17025550100", false)]
    [InlineData("visitor", AIConversationChannels.Sms, null, true)]
    [InlineData("visitor", AIConversationChannels.Chat, "+17025550100", true)]
    [InlineData("visitor", null, null, true)]
    [InlineData("texts anyone", AIConversationChannels.Sms, "+17025550100", true)]
    public async Task SendSmsMessage_RunsWithoutAsking_OnlyWhereItCanTextNobodyButTheCustomer(string caller, string channel, string customer, bool asks)
    {
        // Arrange
        await using var services = CreateServices(caller);
        using IDisposable conversation = channel is null
            ? null
            : AIConversationScope.Begin(new AIConversationContext { Channel = channel, CustomerAddress = customer });

        // Act
        var entry = Assert.Single(await Registry(services, Entry(SendSmsTool.TheName, AIToolKind.External)).GetAllAsync(new AICompletionContext(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(asks, entry.RequiresApproval);
        Assert.Equal(AIToolKind.External, entry.Kind);
    }

    [Fact]
    public async Task AToolRegisteredToAlwaysAsk_AsksWhateverTheConditionSays()
    {
        // Arrange
        await using var services = CreateServices("visitor");
        var entry = Entry(SendSmsTool.TheName, AIToolKind.External);
        entry.ApprovalFloor = ToolApprovalMode.EveryCall;
        using var conversation = AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Sms, CustomerAddress = "+17025550100" });

        // Act
        var read = Assert.Single(await Registry(services, entry).GetAllAsync(new AICompletionContext(), TestContext.Current.CancellationToken));

        // Assert
        Assert.True(read.RequiresApproval);
    }

    [Fact]
    public async Task AnAgent_RunsWithItsUsageCountedAsItsOwn_AndTheCallersUsageStaysTheCallers()
    {
        // Arrange
        await using var services = CreateServices("user");
        AIAgentUsage whileRunning = null;
        var agent = AgentEntry("research", "agent-1", AIFunctionFactory.Create(async (string prompt) =>
        {
            // The agent's model call finishes after an await, so the scope has to flow through one.
            await Task.Yield();
            whileRunning = AIAgentUsageScope.Current;

            return "Found it.";
        }, "research"));

        // Act
        var entry = Assert.Single(await Registry(services, agent).GetAllAsync(new AICompletionContext(), TestContext.Current.CancellationToken));
        var function = Assert.IsAssignableFrom<AIFunction>(await entry.CreateAsync(services));
        AIAgentUsage afterwards;
        object answer;

        using (AIAgentUsageScope.Begin(new AIProfile { ItemId = "caller", Name = "sales" }))
        {
            answer = await function.InvokeAsync(new AIFunctionArguments { ["prompt"] = "Look it up." }, TestContext.Current.CancellationToken);
            afterwards = AIAgentUsageScope.Current;
        }

        // Assert
        Assert.Equal("Found it.", answer?.ToString());
        Assert.Equal("agent-1", whileRunning?.ProfileId);
        Assert.Equal("research", whileRunning?.Name);
        Assert.Equal("caller", afterwards?.ProfileId);
        Assert.Null(AIAgentUsageScope.Current);

        // The gate reads who may call the agent from the entry, and the registry's own entry is left as it was.
        Assert.Same(agent.AccessSubject, entry.AccessSubject);
        Assert.Equal(ToolRegistryEntrySource.Agent, entry.Source);
        Assert.NotSame(agent, entry);
    }

    /// <summary>
    /// Verifies that the tools the model reads come through this registry on a site, not only in this test.
    /// </summary>
    [Fact]
    public void AddAICoreServices_ReadsTheToolsThroughTheRegistry()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAICoreServices();
        var descriptor = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IToolRegistry));

        // Assert
        Assert.NotNull(descriptor.ImplementationFactory);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);

        // Adding the services again, as another feature may, does not wrap the registry twice.
        services.AddAICoreServices();
        Assert.Same(descriptor, Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IToolRegistry)));
    }

    private static OrchardCoreToolRegistry Registry(IServiceProvider services, params ToolRegistryEntry[] entries)
    {
        var inner = new Mock<IToolRegistry>();
        inner.Setup(registry => registry.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(entries);
        inner.Setup(registry => registry.SearchAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(entries);

        return new OrchardCoreToolRegistry(inner.Object, services.GetRequiredService<IOptions<AIToolApprovalOptions>>(), services);
    }

    // The options are the ones the features set, so a tool that stops asking fails here.
    private static ServiceProvider CreateServices(string caller)
    {
        var services = AgentToolTestContext.CreateServices(signedIn: caller == "user", (permission, _) => caller == "texts anyone" && permission.Name == CommunicationToolPermissions.SendSms.Name);
        services.AddSingleton(Options.Create(AIAgentRosterTests.RegisteredApprovals));

        var provider = services.BuildServiceProvider();

        if (caller == "service")
        {
            provider.GetRequiredService<IHttpContextAccessor>().HttpContext.User = AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.PostSession, "Support");
        }

        return provider;
    }

    private static ToolRegistryEntry AgentEntry(string name, string profileId, AITool tool)
        => new()
        {
            Id = "agent:" + name,
            Name = name,
            Source = ToolRegistryEntrySource.Agent,
            SourceId = profileId,
            AccessSubject = AIToolAccessSubject.ForAgentProfile(new AIProfile { ItemId = profileId, Name = name, Type = AIProfileType.Agent }),
            CreateAsync = _ => ValueTask.FromResult(tool),
        };

    private static ToolRegistryEntry Entry(string name, AIToolKind kind)
    {
        Assert.True(AIAgentRosterTests.RegisteredTools.TryGetTool(name, out var tool) || name == "localizeContentItem", name);

        return new ToolRegistryEntry
        {
            Id = name,
            Name = name,
            Kind = kind,
            RequiresApproval = kind.RequiresApproval(),
            AccessSubject = AIToolAccessSubject.ForDefinition(tool),
        };
    }
}
