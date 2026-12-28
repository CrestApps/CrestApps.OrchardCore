using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Tools;
using CrestApps.OrchardCore.Omnichannel.Voice.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Omnichannel;

/// <summary>
/// The tools a phone call, a text conversation and a messaging conversation add, registered with the rules their
/// features declare, and the access gate that decides about them, for the tests of the channels.
/// </summary>
internal static class ChannelToolTestServices
{
    /// <summary>
    /// Gets the registered channel tools.
    /// </summary>
    /// <returns>The tool definitions.</returns>
    public static IOptions<AIToolDefinitionOptions> CreateToolDefinitions()
    {
        var services = new ServiceCollection();

        services.AddCoreAITool<EndCallTool>(EndCallTool.ToolName).Hidden().AsWrite().AnonymousSafe();
        services.AddCoreAITool<CollectSecureDigitsTool>(CollectSecureDigitsTool.ToolName).Hidden().AsWrite().AnonymousSafe();
        services.AddCoreAITool<PressKeysTool>(PressKeysTool.ToolName).Hidden().AsWrite().AnonymousSafe();
        services.AddCoreAITool<TransferToAgentTool>(OmnichannelHandoffHelper.TransferToAgentToolName).Hidden().AsWrite().AnonymousSafe();

        using var provider = services.BuildServiceProvider();

        return Options.Create(provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value);
    }

    /// <summary>
    /// Creates CrestApps.Core's access gate over the given services.
    /// </summary>
    /// <param name="services">The services the gate checks permissions with, or <see langword="null"/> for none.</param>
    /// <returns>The gate.</returns>
    public static IAIToolAccessGate CreateGate(IServiceProvider services = null)
        => new DefaultAIToolAccessGate(services ?? new ServiceCollection().BuildServiceProvider(), NullLogger<DefaultAIToolAccessGate>.Instance);
}
