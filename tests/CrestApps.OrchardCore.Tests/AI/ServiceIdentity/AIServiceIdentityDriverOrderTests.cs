using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using A2AModule = CrestApps.OrchardCore.AI.A2A;
using AIModule = CrestApps.OrchardCore.AI;
using ChatModule = CrestApps.OrchardCore.AI.Chat;
using McpModule = CrestApps.OrchardCore.AI.Mcp;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// The "Run as" editors tell whether the work that runs as a role changed by comparing it with what was remembered
/// before the other editors ran. If the drivers that remember it ran later, every change would look like no change and
/// a lower editor could rewrite the work of a role they may not choose.
/// </summary>
public sealed class AIServiceIdentityDriverOrderTests
{
    [Fact]
    public void ThePostSessionWork_IsRememberedBeforeAnyProfileEditorRuns_AndCheckedAfterThemAll()
        => AssertBrackets(new ChatModule.PostSessionIdentitySnapshotStartup(), new ChatModule.Startup(), new ChatModule.PostSessionIdentityEditorStartup());

    [Fact]
    public void TheWorkflowWork_IsRememberedBeforeAnyEditorRuns_AndCheckedAfterThemAll()
    {
        AssertBrackets(new AIModule.WorkflowToolIdentitySnapshotStartup(), new AIModule.Startup(new ShellConfiguration()), new AIModule.WorkflowToolIdentityEditorStartup());
        AssertBrackets(new AIModule.ChatInteractionsWorkflowToolIdentitySnapshotStartup(), new AIModule.Startup(new ShellConfiguration()), new AIModule.ChatInteractionsWorkflowToolIdentityEditorStartup());
        AssertBrackets(new AIModule.ProfileRoleReachSnapshotStartup(), new AIModule.Startup(new ShellConfiguration()), new AIModule.ProfileRoleReachCheckStartup());
    }

    [Fact]
    public void TheMcpSettingsKey_IsRememberedBySettingsDriver_BeforeTheKeyIdentityDriverRuns()
    {
        var services = new ServiceCollection();
        new McpModule.McpServerStartup(new ShellConfiguration(), Mock.Of<IStringLocalizer<McpModule.McpServerStartup>>()).ConfigureServices(services);

        Assert.True(IndexOf<McpServerSettingsDisplayDriver>(services) < IndexOf<McpServerKeyIdentityDisplayDriver>(services));

        // The host settings driver asks which authentication is being saved, so the settings driver has to set it first.
        Assert.True(IndexOf<McpServerSettingsDisplayDriver>(services) < IndexOf<McpServerHostSettingsDisplayDriver>(services));
    }

    [Fact]
    public void TheA2ASettingsKey_IsRememberedBySettingsDriver_BeforeTheKeyIdentityDriverRuns()
    {
        var services = new ServiceCollection();
        new A2AModule.A2AHostStartup().ConfigureServices(services);

        Assert.True(IndexOf<A2AHostSettingsDisplayDriver>(services) < IndexOf<A2AHostKeyIdentityDisplayDriver>(services));
    }

    private static void AssertBrackets(IStartup snapshot, IStartup editors, IStartup check)
    {
        Assert.True(snapshot.Order < editors.Order, $"{snapshot.GetType().Name} must run before the editors.");
        Assert.True(check.Order > editors.Order, $"{check.GetType().Name} must run after the editors.");
    }

    private static int IndexOf<TDriver>(IServiceCollection services)
    {
        var index = services.ToList().FindIndex(descriptor => descriptor.ImplementationType == typeof(TDriver));

        Assert.True(index >= 0, $"{typeof(TDriver).Name} is not registered.");

        return index;
    }
}
