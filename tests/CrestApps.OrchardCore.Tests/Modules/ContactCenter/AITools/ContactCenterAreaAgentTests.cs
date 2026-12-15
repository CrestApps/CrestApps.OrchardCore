using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ContactCenterAgents = CrestApps.OrchardCore.ContactCenter.AIAgentStartup;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AITools;

/// <summary>
/// The contact center agents after issue #1412's parts C8 and C9: recordings, shared voicemails and callbacks move from
/// the supervisor to the new records agent, the supervisor controls live AI calls, the workspace agent carries the
/// agent's own phone tools and completes their activity, and the setup agent reads and changes the contact center
/// settings and the outbound lines, each at most 20 tools.
/// </summary>
public sealed class ContactCenterAreaAgentTests
{
    [Fact]
    public void RecordsAgent_TakesTheRecordingsVoicemailsAndCallbacks()
    {
        var records = GetAgent(ContactCenterAgents.RecordsAgentName);
        var supervisor = GetAgent(ContactCenterAgents.SupervisorAgentName);

        Assert.Equal(
        [
            "listCallRecordings",
            "getCallRecording",
            "shareCallRecording",
            "eraseCallRecording",
            "listSharedVoicemails",
            "updateSharedVoicemail",
            "callBackSharedVoicemail",
            "deleteSharedVoicemail",
            "listCallbackRequests",
            "scheduleContactCenterCallback",
        ], records.ToolNames.Except(records.SupportingToolNames));
        Assert.Equal(["listRecords", "listContactCenterAgents", "findParty"], records.SupportingToolNames);
        Assert.DoesNotContain(supervisor.ToolNames, records.ToolNames.Except(records.SupportingToolNames).Contains);
        Assert.Contains("controlLiveAIVoiceCall", supervisor.ToolNames);
        Assert.Equal(11, supervisor.ToolNames.Count);
    }

    [Fact]
    public void WorkspaceAgent_CarriesTheAgentsOwnPhoneTools()
    {
        var workspace = GetAgent(ContactCenterAgents.WorkspaceAgentName);

        Assert.Equal(13, workspace.ToolNames.Count);
        Assert.Contains("completeOmnichannelActivity", workspace.ToolNames);
        Assert.Contains("controlMySoftPhoneCall", workspace.ToolNames);
        Assert.Contains("respondToMyCallOffer", workspace.ToolNames);
        Assert.Contains("setMyCallRecordingPaused", workspace.ToolNames);
    }

    [Fact]
    public void SetupAgent_ChangesTheSettingsAndOutboundLinesWithinTwentyTools()
    {
        var setup = GetAgent(ContactCenterAgents.SetupAgentName);

        Assert.Equal(20, setup.ToolNames.Count);
        Assert.Contains("setOutboundLineAgents", setup.ToolNames);
        Assert.Contains("updateSiteSettings", setup.ToolNames);
        Assert.Contains("contactcenter settings page", setup.Instructions);
    }

    [Fact]
    public void EveryContactCenterAgent_HasAtMostTwentyDistinctTools()
    {
        foreach (var agent in GetAgents())
        {
            Assert.InRange(agent.ToolNames.Count, 1, AIAgentOptions.DefaultMaxToolCount);
            Assert.Equal(agent.ToolNames.Count, agent.ToolNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    private static AIAgentDefinition GetAgent(string name)
        => Assert.Single(GetAgents(), agent => agent.Name == name);

    private static List<AIAgentDefinition> GetAgents()
    {
        var services = new ServiceCollection();

        new ContactCenterAgents(new PassThroughStringLocalizer<ContactCenterAgents>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return [.. provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents.Values];
    }
}
