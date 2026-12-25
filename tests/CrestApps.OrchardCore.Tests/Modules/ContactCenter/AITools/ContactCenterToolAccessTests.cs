using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.FileStorage;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AITools;

/// <summary>
/// Who may call the contact center tools whose answer depends on the call: the kind of record deleted, the calls and
/// voicemails the caller may hear, the agents a supervisor oversees, and the media library file an audio clip comes from.
/// </summary>
public sealed class ContactCenterToolAccessTests
{
    private const string CallerId = AgentToolTestContext.UserId;

    private readonly ContactCenterOperationsToolHarness _harness = new();

    [Theory]
    [InlineData("queue", "ManageContactCenterQueues")]
    [InlineData("entryPoint", "ManageContactCenterQueues")]
    [InlineData("BusinessHoursCalendar", "ManageBusinessHoursSchedules")]
    [InlineData("voiceMedia", "ManageContactCenterVoiceMedia")]
    public async Task DeletingARecord_NeedsThePermissionOfItsKind(string kind, string permission)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["kind"] = kind, ["id"] = "record-1" };

        // Act
        var held = await DecideAsync(DeleteContactCenterRecordTool.TheName, arguments, permission);
        var missing = await DecideWithoutAsync(permission, DeleteContactCenterRecordTool.TheName, arguments);

        // Assert
        Assert.True(held.IsAllowed);
        Assert.False(missing.IsAllowed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("agent")]
    public async Task DeletingARecord_OfAnUnknownKind_IsRefused(string kind)
    {
        // Act
        var decision = await DecideAsync(DeleteContactCenterRecordTool.TheName, new() { ["kind"] = kind, ["id"] = "record-1" });

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("queue, entryPoint, businessHoursCalendar, voiceMedia", decision.Reason);
    }

    [Theory]
    [InlineData("ManageBusinessHoursSchedules", true)]
    [InlineData("SomethingElse", false)]
    public async Task AUserWhoMayDeleteOneKind_MayPickTheTool(string held, bool expected)
    {
        // Arrange
        var services = _harness.Build(authorize: (permission, _) => permission.Name == held);
        var policy = new DeleteContactCenterRecordPolicy(services.GetRequiredService<IAuthorizationService>());

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    [Theory]
    [InlineData("ViewContactCenterReports", true, false)]
    [InlineData("MonitorContactCenter", false, true)]
    [InlineData("ContactCenterSignIntoQueues", true, true)]
    [InlineData("SomethingElse", false, false)]
    public async Task AgentsAndSupervisors_MayPickTheToolsThatWorkOnAgents(string held, bool callbacks, bool agentState)
    {
        // Arrange
        var authorizationService = _harness.Build(authorize: (permission, _) => permission.Name == held).GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

        // Act & Assert
        Assert.Equal(callbacks, await new ListCallbackRequestsPolicy(authorizationService).CanOfferAsync(user));
        Assert.Equal(agentState, await new SupervisedAgentPolicy(authorizationService).CanOfferAsync(user));
    }

    [Theory]
    [InlineData(GetCallRecordingTool.TheName)]
    [InlineData(EraseCallRecordingTool.TheName)]
    public async Task ARecording_OpensForWhoTookTheCall_AndForWhoMayHearEveryCall(string toolName)
    {
        // Arrange
        AddRecording("own", CallerId);
        AddRecording("other", "user-2");
        string[] own = ["ListenToOwnCallRecordings", "DeleteCallRecordings"];
        string[] everyone = [.. own, "ListenToAllCallRecordings"];

        // Act & Assert
        Assert.True((await DecideAsync(toolName, new() { ["id"] = "own" }, own)).IsAllowed);
        Assert.False((await DecideAsync(toolName, new() { ["id"] = "other" }, own)).IsAllowed);
        Assert.True((await DecideAsync(toolName, new() { ["id"] = "other" }, everyone)).IsAllowed);
        Assert.False((await DecideAsync(toolName, new() { ["id"] = "own" }, "DeleteCallRecordings")).IsAllowed);
    }

    [Fact]
    public async Task ErasingARecording_NeedsThePermissionToDeleteToo()
    {
        // Arrange
        AddRecording("own", CallerId);

        // Act
        var erase = await DecideWithoutAsync("DeleteCallRecordings", EraseCallRecordingTool.TheName, new() { ["id"] = "own" });
        var read = await DecideWithoutAsync("DeleteCallRecordings", GetCallRecordingTool.TheName, new() { ["id"] = "own" });

        // Assert
        Assert.False(erase.IsAllowed);
        Assert.True(read.IsAllowed);
    }

    [Fact]
    public async Task ARecordingThatDoesNotExist_AndOneTheCallerMayNotHear_GetTheSameAnswer()
    {
        // Arrange
        AddRecording("other", "user-2");

        // Act
        var missing = await DecideAsync(GetCallRecordingTool.TheName, new() { ["id"] = "gone" }, "ListenToOwnCallRecordings");
        var notAllowed = await DecideAsync(GetCallRecordingTool.TheName, new() { ["id"] = "other" }, "ListenToOwnCallRecordings");

        // Assert
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace("other", "gone", StringComparison.Ordinal), missing.Reason);
    }

    [Theory]
    [InlineData(ListCallRecordingsTool.TheName, "agentUserId", "ListenToOwnCallRecordings", "ListenToAllCallRecordings")]
    [InlineData(ListCallbackRequestsTool.TheName, "agentId", "ContactCenterSignIntoQueues", "ViewContactCenterReports")]
    public async Task AnAgent_ListsTheirOwnCalls_WhenTheCallNamesThem(string toolName, string argument, string own, string everyone)
    {
        // Act
        var mine = await DecideAsync(toolName, new() { [argument] = CallerId }, own);
        var colleague = await DecideAsync(toolName, new() { [argument] = "user-2" }, own);
        var all = await DecideAsync(toolName, [], own);
        var supervisor = await DecideAsync(toolName, [], own, everyone);
        var nobody = await DecideAsync(toolName, new() { [argument] = CallerId }, "SomethingElse");

        // Assert
        Assert.True(mine.IsAllowed);
        Assert.False(colleague.IsAllowed);
        Assert.False(all.IsAllowed);
        Assert.Contains($"{argument} set to '{CallerId}'", all.Reason);
        Assert.True(supervisor.IsAllowed);
        Assert.False(nobody.IsAllowed);
    }

    [Theory]
    [InlineData("claim", "New", null, false, true)]
    [InlineData("claim", "Claimed", CallerId, false, true)]
    [InlineData("claim", "Claimed", "user-2", false, false)]
    [InlineData("claim", "Claimed", "user-2", true, true)]
    [InlineData("release", "New", null, false, true)]
    [InlineData("release", "Claimed", CallerId, false, true)]
    [InlineData("release", "Claimed", "user-2", false, false)]
    [InlineData("release", "Claimed", "user-2", true, true)]
    [InlineData("resolve", "New", null, false, true)]
    [InlineData("resolve", "Claimed", "user-2", false, false)]
    [InlineData("resolve", "Resolved", "user-2", false, true)]
    public async Task HandlingAVoicemail_IsForWhoHoldsIt_OrManagesSharedVoicemail(string action, string status, string claimedBy, bool canManage, bool expected)
    {
        // Arrange
        GrantVoicemail(canManage: canManage);
        AddVoicemail("vm-1", "queue-1", Enum.Parse<SharedVoicemailStatus>(status), claimedBy);

        // Act
        var decision = await DecideAsync(UpdateSharedVoicemailTool.TheName, new() { ["id"] = "vm-1", ["action"] = action });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData(UpdateSharedVoicemailTool.TheName)]
    [InlineData(CallBackSharedVoicemailTool.TheName)]
    [InlineData(DeleteSharedVoicemailTool.TheName)]
    public async Task AVoicemail_OfAnotherTeamsQueue_IsRefusedLikeOneThatDoesNotExist(string toolName)
    {
        // Arrange
        GrantVoicemail(canManage: true);
        AddVoicemail("own", "queue-1");
        AddVoicemail("other", "queue-2");

        // Act
        var own = await DecideAsync(toolName, new() { ["id"] = "own", ["action"] = "claim" });
        var other = await DecideAsync(toolName, new() { ["id"] = "other", ["action"] = "claim" });
        var missing = await DecideAsync(toolName, new() { ["id"] = "gone", ["action"] = "claim" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(other.IsAllowed);
        Assert.Equal(other.Reason.Replace("other", "gone", StringComparison.Ordinal), missing.Reason);
    }

    [Fact]
    public async Task DeletingAVoicemail_NeedsToManageSharedVoicemail()
    {
        // Arrange
        GrantVoicemail(canManage: false);
        AddVoicemail("vm-1", "queue-1");

        // Act & Assert
        Assert.False((await DecideAsync(DeleteSharedVoicemailTool.TheName, new() { ["id"] = "vm-1" })).IsAllowed);
        Assert.True((await DecideAsync(CallBackSharedVoicemailTool.TheName, new() { ["id"] = "vm-1" })).IsAllowed);
    }

    [Fact]
    public async Task ListingVoicemails_IsPerQueue_ForSomebodyWhoMayNotUseEveryBox()
    {
        // Arrange
        GrantVoicemail(canManage: true);
        _harness.Queues.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new ActivityQueue { ItemId = "queue-1", Name = "Sales" },
            new ActivityQueue { ItemId = "queue-2", Name = "HR" },
        ]);

        // Act
        var own = await DecideAsync(ListSharedVoicemailsTool.TheName, new() { ["queue"] = "sales" });
        var other = await DecideAsync(ListSharedVoicemailsTool.TheName, new() { ["queue"] = "HR" });
        var all = await DecideAsync(ListSharedVoicemailsTool.TheName);

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(other.IsAllowed);
        Assert.False(all.IsAllowed);
        Assert.Contains("Sales (queue-1)", all.Reason);
        Assert.DoesNotContain("HR", all.Reason);
    }

    [Fact]
    public async Task ListingEveryQueuesVoicemails_IsForWhoManagesTheContactCenter()
    {
        // Arrange
        _harness.VoicemailAccess.Setup(service => service.GetAccessAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedVoicemailAccess { UserId = CallerId, CanAccess = true, AllQueues = true });

        // Act & Assert
        Assert.True((await DecideAsync(ListSharedVoicemailsTool.TheName)).IsAllowed);
    }

    [Theory]
    [InlineData(ListSharedVoicemailsTool.TheName)]
    [InlineData(UpdateSharedVoicemailTool.TheName)]
    [InlineData(CallBackSharedVoicemailTool.TheName)]
    [InlineData(DeleteSharedVoicemailTool.TheName)]
    public async Task SharedVoicemail_IsRefused_ToSomebodyWithoutAccessToIt(string toolName)
    {
        // Arrange
        _harness.VoicemailAccess.Setup(service => service.GetAccessAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SharedVoicemailAccess.None);
        AddVoicemail("vm-1", "queue-1");

        // Act & Assert
        Assert.False((await DecideAsync(toolName, new() { ["id"] = "vm-1", ["queue"] = "queue-1", ["action"] = "claim" })).IsAllowed);
    }

    [Theory]
    [InlineData(FreeContactCenterAgentTool.TheName, "ContactCenterInterveneInCalls")]
    [InlineData(SetContactCenterAgentStateTool.TheName, "ContactCenterInterveneInCalls")]
    [InlineData(SendMessageToContactCenterAgentTool.TheName, "MonitorContactCenter")]
    public async Task ActingOnAnAgent_NeedsThePermission_AndToOverseeOneOfTheirQueues(string toolName, string permission)
    {
        // Arrange
        _harness.AddAgent("agent-1", "maria").AllowedQueueIds = ["queue-1"];
        _harness.AddAgent("agent-2", "omar").AllowedQueueIds = ["queue-2"];
        _harness.OverseenQueueIds.Add("queue-1");

        // Act
        var own = await DecideAsync(toolName, new() { ["agentId"] = "maria" }, permission);
        var other = await DecideAsync(toolName, new() { ["agentId"] = "omar" }, permission);
        var missing = await DecideAsync(toolName, new() { ["agentId"] = "nobody" }, permission);
        var withoutPermission = await DecideWithoutAsync(permission, toolName, new() { ["agentId"] = "maria" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(other.IsAllowed);
        Assert.Equal(other.Reason.Replace("omar", "nobody", StringComparison.Ordinal), missing.Reason);
        Assert.False(withoutPermission.IsAllowed);
    }

    [Theory]
    [InlineData(GetLiveAIVoiceCallTranscriptTool.TheName, "MonitorContactCenter")]
    [InlineData(SendNoteToLiveAIVoiceCallTool.TheName, "MonitorContactCenter")]
    [InlineData(SendNoteToLiveAIVoiceCallTool.TheName, "ContactCenterInterveneInCalls")]
    public async Task ALiveAICall_OpensForTheSupervisorsOfItsCampaign_AndForWhoMayMonitorEveryAICall(string toolName, string needed)
    {
        // Arrange
        string[] supervisor = ["MonitorContactCenter", "ContactCenterInterveneInCalls"];
        _harness.OverseenQueueIds.Add(ContactCenterConstants.CampaignQueue.CreateId("campaign-1"));
        _harness.AddLiveAICall("own", "campaign-1");
        _harness.AddLiveAICall("other", "campaign-2");
        _harness.AddLiveAICall("none", campaignId: null);

        // Act
        var own = await DecideAsync(toolName, new() { ["activityId"] = "own" }, supervisor);
        var other = await DecideAsync(toolName, new() { ["activityId"] = "other" }, supervisor);
        var none = await DecideAsync(toolName, new() { ["activityId"] = "none" }, supervisor);
        var missing = await DecideAsync(toolName, new() { ["activityId"] = "gone" }, supervisor);
        var everyCall = await DecideAsync(toolName, new() { ["activityId"] = "none" }, [.. supervisor, ContactCenterPermissions.MonitorAllAICalls.Name]);
        var withoutPermission = await DecideWithoutAsync(needed, toolName, new() { ["activityId"] = "own" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(other.IsAllowed);
        Assert.False(none.IsAllowed);
        Assert.Equal(other.Reason.Replace("other", "gone", StringComparison.Ordinal), missing.Reason);
        Assert.True(everyCall.IsAllowed);
        Assert.False(withoutPermission.IsAllowed);
    }

    [Fact]
    public async Task AnAgent_ChangesTheirOwnState_WithoutBeingASupervisor()
    {
        // Act
        var own = await DecideAsync(SetContactCenterAgentStateTool.TheName, new() { ["action"] = "signOut" }, "ContactCenterSignIntoQueues");
        var colleague = await DecideAsync(SetContactCenterAgentStateTool.TheName, new() { ["action"] = "signOut", ["agentId"] = "maria" }, "ContactCenterSignIntoQueues");
        var notAnAgent = await DecideAsync(SetContactCenterAgentStateTool.TheName, new() { ["action"] = "signOut" }, "ContactCenterInterveneInCalls");

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(colleague.IsAllowed);
        Assert.False(notAnAgent.IsAllowed);
    }

    [Fact]
    public async Task WithoutTheQueuesFeature_AnAgentChangesTheirOwnState_AndNobodyActsOnAnotherAgent()
    {
        // Arrange: the Agents feature registers the tool, the Queues feature the service that tells who supervises whom.
        var agents = new Mock<IAgentProfileManager>();
        agents.Setup(manager => manager.FindByIdAsync("agent-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile { ItemId = "agent-1", UserId = "user-2", AllowedQueueIds = ["queue-1"] });
        var collection = AgentToolTestContext.CreateServices();
        collection.AddSingleton(agents.Object);
        using var services = collection.BuildServiceProvider();

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(SetContactCenterAgentStateTool.TheName, services, new() { ["action"] = "signOut" });
        var other = await AIToolAccessTestServices.DecideAsync(SetContactCenterAgentStateTool.TheName, services, new() { ["action"] = "signOut", ["agentId"] = "agent-1" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(other.IsAllowed);
    }

    [Theory]
    [InlineData("audio/holiday.wav", "audio/holiday.wav")]
    [InlineData("/media/audio/holiday.wav", "audio/holiday.wav")]
    [InlineData("private/none.wav", "private/none.wav")]
    public async Task AudioFromTheMediaLibrary_NeedsTheRightToThatFile(string mediaPath, string checkedPath)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["name"] = "Holiday greeting", ["mediaPath"] = mediaPath };
        using var services = CreateMediaServices((_, _) => true);
        using var withoutFolder = CreateMediaServices((permission, resource) => permission.Name != "ManageMediaFolder" || resource is not string);
        using var withoutMedia = CreateMediaServices((permission, _) => permission.Name != "ManageMediaContent");

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(SaveVoiceMediaTool.TheName, services, arguments);
        var folderRefused = await AIToolAccessTestServices.DecideAsync(SaveVoiceMediaTool.TheName, withoutFolder, arguments);
        var mediaRefused = await AIToolAccessTestServices.DecideAsync(SaveVoiceMediaTool.TheName, withoutMedia, arguments);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.Contains(("ManageMediaFolder", (object)checkedPath), services.GetRequiredService<FakeAuthorizationService>().Checks);
        Assert.False(folderRefused.IsAllowed);
        Assert.False(mediaRefused.IsAllowed);
    }

    [Fact]
    public async Task RenamingAClip_NeedsOnlyToManageTheVoiceMediaLibrary()
    {
        // Act
        var allowed = await DecideAsync(SaveVoiceMediaTool.TheName, new() { ["id"] = "clip-1", ["name"] = "Holiday greeting" }, "ManageContactCenterVoiceMedia");
        var refused = await DecideWithoutAsync("ManageContactCenterVoiceMedia", SaveVoiceMediaTool.TheName, new() { ["id"] = "clip-1", ["name"] = "Holiday greeting" });

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(refused.IsAllowed);
    }

    [Theory]
    [InlineData(DeleteContactCenterRecordTool.TheName)]
    [InlineData(ListCallRecordingsTool.TheName)]
    [InlineData(ListCallbackRequestsTool.TheName)]
    [InlineData(ListSharedVoicemailsTool.TheName)]
    [InlineData(FreeContactCenterAgentTool.TheName)]
    [InlineData(SaveVoiceMediaTool.TheName)]
    public async Task AVisitor_IsRefused(string toolName)
    {
        // Arrange
        var services = _harness.Build(signedIn: false);

        // Act & Assert
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["kind"] = "queue" })).IsAllowed);
    }

    private Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments = null, params string[] held)
    {
        var services = _harness.Build(authorize: (permission, _) => held.Length == 0 || held.Contains(permission.Name));

        return AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }

    private Task<AIToolAccessDecision> DecideWithoutAsync(string missing, string toolName, Dictionary<string, object> arguments)
    {
        var services = _harness.Build(authorize: (permission, _) => permission.Name != missing);

        return AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }

    private void AddRecording(string id, string agentUserId)
    {
        _harness.Recordings.Setup(store => store.FindByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(new CallRecording
        {
            ItemId = id,
            AgentUserId = agentUserId,
            StoredUtc = ContactCenterOperationsToolHarness.Now,
            StorageReference = "recording",
        });
    }

    private void AddVoicemail(string id, string queueId, SharedVoicemailStatus status = SharedVoicemailStatus.New, string claimedBy = null)
    {
        _harness.VoicemailManager.Setup(manager => manager.FindByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedVoicemail { ItemId = id, QueueId = queueId, Status = status, ClaimedByUserId = claimedBy });
    }

    private void GrantVoicemail(bool canManage)
    {
        _harness.VoicemailAccess.Setup(service => service.GetAccessAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedVoicemailAccess { UserId = CallerId, CanAccess = true, QueueIds = ["queue-1"], CanManage = canManage });
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task ANoteIntoALiveAICall_NeedsToInterveneInCalls_AndToMonitorTheContactCenter(bool mayIntervene, bool mayMonitor, bool expected)
    {
        // Arrange
        _harness.OverseenQueueIds.Add(ContactCenterConstants.CampaignQueue.CreateId("campaign-1"));
        _harness.AddLiveAICall("own", "campaign-1");
        var services = _harness.Build(authorize: (permission, _) =>
            (permission.Name == ContactCenterPermissions.InterveneInCalls.Name && mayIntervene) ||
            (permission.Name == ContactCenterPermissions.MonitorContactCenter.Name && mayMonitor));

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SendNoteToLiveAIVoiceCallTool.TheName, services, new() { ["activityId"] = "own" });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    private static ServiceProvider CreateMediaServices(Func<Permission, object, bool> authorize)
    {
        var file = new Mock<IFileStoreEntry>();
        var store = new Mock<IMediaFileStore>();
        store.Setup(value => value.GetFileInfoAsync("audio/holiday.wav")).ReturnsAsync(file.Object);

        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        services.AddSingleton(store.Object);

        return services.BuildServiceProvider();
    }
}
