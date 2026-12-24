using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements;
using CrestApps.OrchardCore.Omnichannel.Voice.Tools;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell.Configuration;
using VoiceStartup = CrestApps.OrchardCore.Omnichannel.Voice.Startup;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel;

/// <summary>
/// The tools a phone call or a text conversation gives the AI run for the customer, who is never signed in. A rule that asks
/// for a permission, or an approval nobody on a call can answer, would leave a call that cannot be ended or handed over.
/// </summary>
public sealed class LiveConversationToolAccessTests
{
    public static TheoryData<string> ConversationTools =>
    [
        EndCallTool.ToolName,
        PressKeysTool.ToolName,
        CollectSecureDigitsTool.ToolName,
        OmnichannelHandoffHelper.TransferToAgentToolName,
    ];

    [Theory]
    [MemberData(nameof(ConversationTools))]
    public async Task ACustomer_MayUseTheTool(string toolName)
    {
        // Arrange
        await using var services = BuildServices();
        var tool = services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[toolName];
        var customer = AIToolCaller.FromPrincipal(new ClaimsPrincipal(new ClaimsIdentity()));
        var gate = services.GetService<IAIToolAccessGate>() ?? new DefaultAIToolAccessGate(services, NullLogger<DefaultAIToolAccessGate>.Instance);

        // Act
        var decision = await gate.CanCallAsync(
            AIToolAccessSubject.ForDefinition(tool),
            customer,
            new AIFunctionArguments { Services = services },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(ConversationTools))]
    public void TheTool_RunsWithoutAnApproval(string toolName)
    {
        // Arrange
        using var services = BuildServices();

        // Act
        var tool = services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[toolName];

        // Assert
        Assert.False(tool.RequiresApproval);
    }

    private static ServiceProvider BuildServices()
    {
        var shellConfiguration = new Mock<IShellConfiguration>();
        shellConfiguration
            .Setup(configuration => configuration.GetSection(It.IsAny<string>()))
            .Returns((string key) => new ConfigurationBuilder().Build().GetSection(key));

        var services = new ServiceCollection();
        services.AddLogging();
        new VoiceStartup(new PassThroughStringLocalizer<VoiceStartup>()).ConfigureServices(services);
        new AISubjectFlowStartup(new PassThroughStringLocalizer<AISubjectFlowStartup>(), shellConfiguration.Object).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
