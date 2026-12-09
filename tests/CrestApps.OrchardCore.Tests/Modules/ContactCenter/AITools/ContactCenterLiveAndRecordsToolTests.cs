using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TransferRequest = CrestApps.OrchardCore.ContactCenter.Core.Models.TransferRequest;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AITools;

/// <summary>
/// The contact center tools of issue #1412's parts C8 and C9 that act on live calls and the agent's own work: a
/// supervisor ends an AI call or hands it to another AI profile only for a campaign whose queue they supervise; a
/// callback is scheduled through the callback service, never to a number that opted out; and the agent's own tools
/// (recording pause, voicemail delete, call offer, transfer) reach only the caller's own call, offer and inbox.
/// </summary>
public sealed class ContactCenterLiveAndRecordsToolTests
{
    private const string CallerId = AgentToolTestContext.UserId;

    private readonly ContactCenterOperationsToolHarness _harness = new();
    private readonly Mock<ICallbackService> _callbacks = new();
    private readonly Mock<IConsentService> _consent = new();
    private readonly Mock<IAgentRecordingControlService> _recording = new();
    private readonly Mock<ITelephonyInteractionStore> _inbox = new();
    private readonly Mock<IPendingIncomingCallOfferService> _offers = new();
    private readonly Mock<IContactCenterCallCommandService> _commands = new();
    private readonly Mock<IContactCenterTransferService> _transfers = new();

    public ContactCenterLiveAndRecordsToolTests()
    {
        _consent.Setup(service => service.GetAsync(It.IsAny<ConsentQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(ConsentStatus.NotOptedOut);
        _callbacks.Setup(service => service.ScheduleAsync(It.IsAny<CallbackRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CallbackRequest request, CancellationToken _) =>
            {
                request.ItemId = "callback-1";
                request.Status = CallbackRequestStatus.Pending;

                return request;
            });
        _harness.Queues.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActivityQueue { ItemId = "queue-1", Name = "Support" }]);
        _harness.Queues.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id == "queue-1" ? new ActivityQueue { ItemId = "queue-1", Name = "Support" } : null));

        _harness.Configure = services =>
        {
            services.AddSingleton<CrestApps.OrchardCore.PhoneNumbers.IPhoneNumberService>(new CrestApps.OrchardCore.PhoneNumbers.Core.Services.DefaultPhoneNumberService());
            services.AddSingleton(_callbacks.Object);
            services.AddSingleton(_consent.Object);
            services.AddSingleton(_recording.Object);
            services.AddSingleton(_inbox.Object);
            services.AddSingleton(_offers.Object);
            services.AddSingleton(_commands.Object);
            services.AddSingleton(_transfers.Object);
            services.AddSingleton(Mock.Of<IContactCenterFeatureWorkManager>(manager => manager.TryEnter(It.IsAny<string>()) == Mock.Of<IContactCenterFeatureWorkLease>()));
            services.AddSingleton(Mock.Of<ICatalog<OmnichannelCampaign>>());

            var site = new Mock<ISite>();
            var siteService = new Mock<ISiteService>();
            siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);
            services.AddSingleton(siteService.Object);

            var profiles = new Mock<IAIProfileManager>();
            profiles.Setup(manager => manager.FindByIdAsync("profile-2", It.IsAny<CancellationToken>())).ReturnsAsync(new AIProfile { ItemId = "profile-2" });
            services.AddSingleton(profiles.Object);
        };
    }

    [Fact]
    public async Task ControlLiveAIVoiceCall_EndsACallOfASupervisedCampaign()
    {
        _harness.OverseenQueueIds.Add(ContactCenterConstants.CampaignQueue.CreateId("campaign-1"));
        _harness.AddLiveAICall("activity-1", "campaign-1");
        _harness.AISupervision.Setup(service => service.EndAsync("activity-1", It.IsAny<CancellationToken>())).ReturnsAsync(new AIVoiceCallActionResult(true, "The call ended."));

        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ControlLiveAIVoiceCallTool(), _harness.Build(), new()
        {
            ["activityId"] = "activity-1",
            ["action"] = "end",
        }));

        Assert.True(json.GetProperty("succeeded").GetBoolean());
        _harness.AISupervision.Verify(service => service.EndAsync("activity-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ControlLiveAIVoiceCall_HandsTheCallToAnotherAIProfile()
    {
        _harness.OverseenQueueIds.Add(ContactCenterConstants.CampaignQueue.CreateId("campaign-1"));
        _harness.AddLiveAICall("activity-1", "campaign-1");
        _harness.AISupervision.Setup(service => service.SwitchProfileAsync("activity-1", "profile-2", It.IsAny<CancellationToken>())).ReturnsAsync(new AIVoiceCallActionResult(true, null));

        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ControlLiveAIVoiceCallTool(), _harness.Build(), new()
        {
            ["activityId"] = "activity-1",
            ["action"] = "switchProfile",
            ["aiProfileId"] = "profile-2",
        }));

        Assert.True(json.GetProperty("succeeded").GetBoolean());
        _harness.AISupervision.Verify(service => service.SwitchProfileAsync("activity-1", "profile-2", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ControlLiveAIVoiceCall_LeavesACallOutsideTheSupervisorsQueuesAndRefusesATransfer()
    {
        _harness.AddLiveAICall("activity-1", "campaign-9");

        var outside = await AgentToolTestContext.InvokeAsync(new ControlLiveAIVoiceCallTool(), _harness.Build(), new() { ["activityId"] = "activity-1", ["action"] = "end" });
        var transfer = await AgentToolTestContext.InvokeAsync(new ControlLiveAIVoiceCallTool(), _harness.Build(), new() { ["activityId"] = "activity-1", ["action"] = "transfer" });
        var notAllowed = await AgentToolTestContext.InvokeAsync(new ControlLiveAIVoiceCallTool(), _harness.Build(authorize: (permission, _) => permission.Name != ContactCenterPermissions.InterveneInCalls.Name), new() { ["activityId"] = "activity-1", ["action"] = "end" });

        Assert.StartsWith("Nothing was done: No live AI call you supervise", outside);
        Assert.StartsWith("Nothing was done: action must be end or switchProfile.", transfer);
        Assert.Equal(ContactCenterSetupToolBase.NotAllowedMessage, notAllowed);
        _harness.AISupervision.Verify(service => service.EndAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ScheduleContactCenterCallback_SchedulesACallbackForAQueue()
    {
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ScheduleContactCenterCallbackTool(), _harness.Build(), new()
        {
            ["phoneNumber"] = "+1 (702) 555-0104",
            ["queueId"] = "Support",
            ["notes"] = "Asked about the refund",
        }));

        Assert.Equal("callback-1", json.GetProperty("scheduled").GetProperty("id").GetString());
        _callbacks.Verify(service => service.ScheduleAsync(It.Is<CallbackRequest>(request => request.Destination == "+17025550104" && request.QueueId == "queue-1" && request.Notes == "Asked about the refund"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ScheduleContactCenterCallback_RefusesANumberThatOptedOut()
    {
        _consent.Setup(service => service.GetAsync(It.IsAny<ConsentQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(ConsentStatus.OptedOutBy(ConsentSourceNames.DoNotCallLists));

        var result = await AgentToolTestContext.InvokeAsync(new ScheduleContactCenterCallbackTool(), _harness.Build(), new()
        {
            ["phoneNumber"] = "+17025550104",
            ["queueId"] = "queue-1",
        });

        Assert.StartsWith("Nothing was scheduled: +17025550104 has asked not to be called", result);
        _callbacks.Verify(service => service.ScheduleAsync(It.IsAny<CallbackRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ScheduleContactCenterCallback_RefusesACallerWithoutManageDialer()
    {
        var result = await AgentToolTestContext.InvokeAsync(new ScheduleContactCenterCallbackTool(), _harness.Build(authorize: (permission, _) => permission.Name != ContactCenterPermissions.ManageDialer.Name), new()
        {
            ["phoneNumber"] = "+17025550104",
            ["queueId"] = "queue-1",
        });

        Assert.Equal(ContactCenterSetupToolBase.NotAllowedMessage, result);
        Assert.Empty(_callbacks.Invocations);
    }

    [Fact]
    public async Task SetMyCallRecordingPaused_PausesTheCallersOwnLiveCall()
    {
        AddMyCall();
        _recording.Setup(service => service.PauseAsync("interaction-1", CallerId, It.IsAny<ClaimsPrincipal>(), "card number", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentRecordingControlResult { Succeeded = true, IsPaused = true });

        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetMyCallRecordingPausedTool(), _harness.Build(), new()
        {
            ["paused"] = true,
            ["reason"] = "card number",
        }));

        Assert.True(json.GetProperty("paused").GetBoolean());
        _recording.Verify(service => service.PauseAsync("interaction-1", CallerId, It.IsAny<ClaimsPrincipal>(), "card number", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SetMyCallRecordingPaused_SaysWhenTheCallerIsNotOnACall()
    {
        _harness.AddAgent("agent-1", "caller").UserId = CallerId;

        var result = await AgentToolTestContext.InvokeAsync(new SetMyCallRecordingPausedTool(), _harness.Build(), new() { ["paused"] = true });

        Assert.Equal("Nothing was changed: you are not on a contact center call right now.", result);
        Assert.Empty(_recording.Invocations);
    }

    [Fact]
    public async Task DeleteMyVoicemail_DeletesAVoicemailOfTheCallersOwnInbox()
    {
        var entry = new TelephonyInteraction { InteractionId = "vm-1", CallId = "call-1", UserId = CallerId, IsVoicemail = true };
        _inbox.Setup(store => store.FindByInteractionIdAsync(CallerId, "vm-1", It.IsAny<CancellationToken>())).ReturnsAsync(entry);

        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new DeleteMyVoicemailTool(), _harness.Build(), new() { ["voicemailId"] = "vm-1" }));

        Assert.Equal("vm-1", json.GetProperty("deleted").GetString());
        _inbox.Verify(store => store.DeleteAsync(entry, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteMyVoicemail_RefusesAVoicemailThatIsNotInTheCallersInbox()
    {
        var result = await AgentToolTestContext.InvokeAsync(new DeleteMyVoicemailTool(), _harness.Build(), new() { ["voicemailId"] = "vm-9" });

        Assert.StartsWith("Nothing was deleted: no voicemail in your inbox has the id 'vm-9'.", result);
        _inbox.Verify(store => store.DeleteAsync(It.IsAny<TelephonyInteraction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RespondToMyCallOffer_DeclinesTheCallRingingTheCaller()
    {
        _offers.Setup(service => service.GetForUserAsync(CallerId, It.IsAny<CancellationToken>())).ReturnsAsync(new PendingIncomingCallOffer
        {
            Context = new IncomingCallContext { Properties = new Dictionary<string, string> { ["reservationId"] = "reservation-1" } },
        });
        _commands.Setup(service => service.DeclineInboundOfferAsync("reservation-1", CallerId, It.IsAny<CancellationToken>())).ReturnsAsync(new CallCommandResult { Succeeded = true });

        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new RespondToMyCallOfferTool(), _harness.Build(), new() { ["action"] = "decline" }));

        Assert.True(json.GetProperty("succeeded").GetBoolean());
        _commands.Verify(service => service.DeclineInboundOfferAsync("reservation-1", CallerId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RespondToMyCallOffer_SaysWhenNoCallIsRinging()
    {
        var result = await AgentToolTestContext.InvokeAsync(new RespondToMyCallOfferTool(), _harness.Build(), new() { ["action"] = "accept" });

        Assert.Equal("Nothing was done: no call is ringing you right now.", result);
        Assert.Empty(_commands.Invocations);
    }

    [Fact]
    public async Task TransferMyContactCenterCall_TransfersTheCallersOwnCallToAQueue()
    {
        AddMyCall();
        _transfers.Setup(service => service.TransferAsync(It.IsAny<TransferRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(new TransferResult { Succeeded = true });

        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new TransferMyContactCenterCallTool(), _harness.Build(), new()
        {
            ["action"] = "transfer",
            ["targetType"] = "queue",
            ["target"] = "Support",
        }));

        Assert.True(json.GetProperty("succeeded").GetBoolean());
        _transfers.Verify(service => service.TransferAsync(It.Is<TransferRequest>(request => request.InteractionId == "interaction-1" && request.TargetType == InteractionTransferTargetType.Queue && request.TargetId == "queue-1" && request.InitiatedByUserId == CallerId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TransferMyContactCenterCall_RefusesWhenTheCallerIsNotOnACall()
    {
        var result = await AgentToolTestContext.InvokeAsync(new TransferMyContactCenterCallTool(), _harness.Build(), new()
        {
            ["action"] = "transfer",
            ["targetType"] = "queue",
            ["target"] = "Support",
        });

        Assert.StartsWith("Nothing was done: you have no contact center agent profile", result);
        Assert.Empty(_transfers.Invocations);
    }

    private void AddMyCall()
    {
        _harness.AddAgent("agent-1", "caller").UserId = CallerId;
        var interaction = _harness.AddInteraction("interaction-1", "queue-1", "agent-1");
        _harness.Interactions.Setup(manager => manager.FindActiveByAgentAsync("agent-1", It.IsAny<CancellationToken>())).ReturnsAsync(interaction);
    }
}
