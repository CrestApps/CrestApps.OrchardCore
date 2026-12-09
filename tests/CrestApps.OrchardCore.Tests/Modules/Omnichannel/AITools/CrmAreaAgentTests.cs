using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.AITools;

/// <summary>
/// The CRM, messaging, phone number and contact center agents carry the tools of issue #1412's parts C5 to C9: each tool
/// on the agent that owns its job, none of them twice, and no agent over 20 tools.
/// </summary>
public sealed class CrmAreaAgentTests
{
    [Fact]
    public void PhoneNumbersAgent_TakesTheTelnyxDoNotCallAndVerificationTools()
    {
        var agent = GetAgent<global::CrestApps.OrchardCore.PhoneNumbers.AIAgentStartup>(global::CrestApps.OrchardCore.PhoneNumbers.AIAgentStartup.AgentName);

        Assert.Equal(
        [
            "getTelnyxConnectionStatus",
            "listTelnyxNumbers",
            "searchTelnyxAvailableNumbers",
            "setTelnyxNumberCallerName",
            "listLocalDncLists",
            "getLocalDncListImportErrors",
            "importLocalDncList",
            "setLocalDncListImportState",
            "deleteLocalDncList",
            "listPhoneNumberVerifications",
            "retryPhoneNumberVerifications",
            "listNotInServiceNumbers",
            "setNumberNotInService",
        ], agent.ToolNames);
    }

    [Fact]
    public void CrmAgent_CarriesTheRecordAndActivityToolsOfPartC6()
    {
        var crm = GetAgent<global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup>(global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup.CrmAgentName);
        var setup = GetAgent<global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup>(global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup.OmnichannelSetupAgentName);

        Assert.Equal(20, crm.ToolNames.Count);
        Assert.Contains("listCrmRecords", crm.ToolNames);
        Assert.Contains("saveCrmRecord", crm.ToolNames);
        Assert.Contains("createOmnichannelActivity", crm.ToolNames);
        Assert.Contains("updateOmnichannelActivities", crm.ToolNames);
        Assert.Contains("saveRecord", crm.ToolNames);
        Assert.Equal(11, setup.ToolNames.Count);
        Assert.Contains("deleteOmnichannelAddress", setup.ToolNames);
        Assert.Contains("saveSubjectFlowSettings", setup.ToolNames);
        Assert.DoesNotContain("never deleted", setup.Instructions.Replace("Campaigns and campaign groups are never deleted", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void CrmAgents_NoLongerCarryThePhoneNumberTools()
    {
        var crm = GetAgent<global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup>(global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup.CrmAgentName);
        var setup = GetAgent<global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup>(global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup.OmnichannelSetupAgentName);
        var phoneTools = GetAgent<global::CrestApps.OrchardCore.PhoneNumbers.AIAgentStartup>(global::CrestApps.OrchardCore.PhoneNumbers.AIAgentStartup.AgentName).ToolNames;

        Assert.DoesNotContain(crm.ToolNames, phoneTools.Contains);
        Assert.DoesNotContain(setup.ToolNames, phoneTools.Contains);
        Assert.DoesNotContain("Telnyx", setup.Instructions);
        Assert.DoesNotContain("verification", crm.Instructions);
    }

    [Fact]
    public void MessagingAgents_SplitTheInboxFromTheSetup()
    {
        var service = GetAgent<global::CrestApps.OrchardCore.Omnichannel.Messaging.AIAgentStartup>(global::CrestApps.OrchardCore.Omnichannel.Messaging.AIAgentStartup.AgentName);
        var setup = GetAgent<global::CrestApps.OrchardCore.Omnichannel.Messaging.AIAgentStartup>(global::CrestApps.OrchardCore.Omnichannel.Messaging.AIAgentStartup.SetupAgentName);

        Assert.Equal(12, service.ToolNames.Count);
        Assert.Contains("setMessagingAvailability", service.ToolNames);
        Assert.Contains("listMailingLists", service.ToolNames);
        Assert.Contains("listMessagingReplyTemplates", service.ToolNames);
        Assert.DoesNotContain(service.ToolNames, name => name.Contains("Ticket", StringComparison.Ordinal) || name.Contains("ServiceLevel", StringComparison.Ordinal));
        Assert.DoesNotContain("ticket", service.Description.Replace("tickets agent", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(13, setup.ToolNames.Count);
        Assert.Contains("suppressEmailAddresses", setup.ToolNames);
        Assert.Contains("setTextingAgents", setup.ToolNames);
        Assert.Contains("saveRecord", setup.ToolNames);
    }

    [Theory]
    [InlineData(typeof(global::CrestApps.OrchardCore.PhoneNumbers.AIAgentStartup))]
    [InlineData(typeof(global::CrestApps.OrchardCore.Omnichannel.Managements.AIAgentStartup))]
    [InlineData(typeof(global::CrestApps.OrchardCore.Omnichannel.Messaging.AIAgentStartup))]
    [InlineData(typeof(global::CrestApps.OrchardCore.ContactCenter.AIAgentStartup))]
    public void EveryAgentOfTheArea_HasAtMostTwentyDistinctTools(Type startupType)
    {
        foreach (var agent in GetAgents(startupType))
        {
            Assert.InRange(agent.ToolNames.Count, 1, AIAgentOptions.DefaultMaxToolCount);
            Assert.Equal(agent.ToolNames.Count, agent.ToolNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    internal static AIAgentDefinition GetAgent<TStartup>(string name)
        where TStartup : StartupBase
        => Assert.Single(GetAgents(typeof(TStartup)), agent => agent.Name == name);

    internal static IReadOnlyCollection<AIAgentDefinition> GetAgents(Type startupType)
    {
        var services = new ServiceCollection();
        var localizer = Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(startupType));
        var startup = (StartupBase)Activator.CreateInstance(startupType, localizer);

        startup.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return [.. provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents.Values];
    }
}
