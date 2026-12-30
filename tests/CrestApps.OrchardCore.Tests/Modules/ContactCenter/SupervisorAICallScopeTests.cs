using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Endpoints;
using CrestApps.OrchardCore.ContactCenter.Endpoints.Api;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Indexes;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// SEC-P7: supervision of people's calls is limited to the supervisor's queues and campaigns, but the AI-call list,
/// transcript, note, take-over, end and listen handlers checked only the tenant-wide permissions, and the transcript
/// answered for any activity with an AI session, live or long over. A supervisor now sees and acts on the AI calls of
/// their campaigns (every AI call with Monitor every AI call), and a past call's transcript is not read here.
/// </summary>
public sealed class SupervisorAICallScopeTests
{
    private const string SupervisorId = "supervisor-1";

    [Fact]
    public async Task AScopedSupervisor_CanReadTheTranscriptOfTheirCampaignsAICall_ButNotAnothers()
    {
        // Arrange
        var harness = new Harness(MonitorAndIntervene());

        // Act
        var ours = await SupervisorAICallsEndpoints.HandleTranscriptAsync("ours", null, harness.Authorization, harness.Activities.Object, harness.Prompts.Object, harness.QueueAuthorization, Harness.Clock, Harness.Request());
        var theirs = await SupervisorAICallsEndpoints.HandleTranscriptAsync("theirs", null, harness.Authorization, harness.Activities.Object, harness.Prompts.Object, harness.QueueAuthorization, Harness.Clock, Harness.Request());
        var unscoped = await SupervisorAICallsEndpoints.HandleTranscriptAsync("unscoped", null, harness.Authorization, harness.Activities.Object, harness.Prompts.Object, harness.QueueAuthorization, Harness.Clock, Harness.Request());

        // Assert
        Assert.Equal(200, Status(ours));
        Assert.Equal(403, Status(theirs));
        Assert.Equal(403, Status(unscoped));
    }

    [Fact]
    public async Task TheTranscriptOfAnEndedCall_IsNotReadOnTheDashboard()
    {
        // Arrange: a call that ended long ago; its conversation is read where the recordings permission is checked.
        var harness = new Harness([.. MonitorAndIntervene(), ContactCenterPermissions.ListenToAllCallRecordings.Name]);

        // Act
        var ended = await SupervisorAICallsEndpoints.HandleTranscriptAsync("ended", null, harness.Authorization, harness.Activities.Object, harness.Prompts.Object, harness.QueueAuthorization, Harness.Clock, Harness.Request());

        // Assert
        var transcript = JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<IValueHttpResult>(ended).Value);

        Assert.Equal(1, transcript.GetProperty("Total").GetInt32());
        Assert.Empty(transcript.GetProperty("Turns").EnumerateArray());
    }

    [Fact]
    public async Task TheTranscriptOfAnEndedCall_OfAnotherCampaign_IsForbidden()
    {
        // Arrange
        var harness = new Harness(MonitorAndIntervene());

        // Act
        var ended = await SupervisorAICallsEndpoints.HandleTranscriptAsync("theirs-ended", null, harness.Authorization, harness.Activities.Object, harness.Prompts.Object, harness.QueueAuthorization, Harness.Clock, Harness.Request());

        // Assert
        Assert.Equal(403, Status(ended));
    }

    [Fact]
    public async Task MonitorEveryAICall_OpensTheCallsOfAnyCampaign()
    {
        var harness = new Harness([.. MonitorAndIntervene(), ContactCenterPermissions.MonitorAllAICalls.Name]);

        var theirs = await SupervisorAICallsEndpoints.HandleTranscriptAsync("theirs", null, harness.Authorization, harness.Activities.Object, harness.Prompts.Object, harness.QueueAuthorization, Harness.Clock, Harness.Request());
        var unscoped = await SupervisorAICallsEndpoints.HandleTranscriptAsync("unscoped", null, harness.Authorization, harness.Activities.Object, harness.Prompts.Object, harness.QueueAuthorization, Harness.Clock, Harness.Request());

        Assert.Equal(200, Status(theirs));
        Assert.Equal(200, Status(unscoped));
    }

    [Fact]
    public async Task AScopedSupervisor_CantSendANote_TakeOver_EndOrListenTo_AnotherCampaignsAICall()
    {
        // Arrange
        var harness = new Harness(MonitorAndIntervene());

        // Act
        var note = await SupervisorAICallsEndpoints.HandleNoteAsync("theirs", new SupervisorAICallsEndpoints.NoteRequest { Note = "Offer the discount." }, harness.Authorization, harness.Antiforgery.Object, [harness.Supervision.Object], harness.Activities.Object, harness.QueueAuthorization, Harness.Request());
        var takeOver = await SupervisorAICallsEndpoints.HandleTakeOverAsync("theirs", harness.Authorization, harness.Antiforgery.Object, [harness.Supervision.Object], harness.Agents.Object, harness.Activities.Object, harness.QueueAuthorization, Harness.Request());
        var end = await SupervisorAICallsEndpoints.HandleEndAsync("theirs", harness.Authorization, harness.Antiforgery.Object, [harness.Supervision.Object], harness.Activities.Object, harness.QueueAuthorization, Harness.Request());
        var listen = await SupervisorAICallsEndpoints.HandleListenAsync("theirs", harness.Authorization, harness.Antiforgery.Object, harness.Activities.Object, harness.PhoneCalls.Object, harness.QueueAuthorization, Harness.Request());

        // Assert
        Assert.Equal(403, Status(note));
        Assert.Equal(403, Status(takeOver));
        Assert.Equal(403, Status(end));
        Assert.Equal(403, Status(listen));
        harness.Supervision.VerifyNoOtherCalls();
        harness.PhoneCalls.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TheLiveCallsApi_RefusesAScopedSupervisor_AnotherCampaignsAICall()
    {
        // Arrange: a queue-scoped supervisor with an OpenID token reaches the same calls through api/ai/v1/live-calls.
        var harness = new Harness(MonitorAndIntervene());
        var transfers = new Mock<IAIVoiceCallTransfers>(MockBehavior.Strict);

        // Act
        var note = await AILiveCallsApiEndpoints.NoteAsync("theirs", new ApiAILiveCallNote { Note = "Offer the discount." }, Harness.Request(), harness.Authorization, [harness.Supervision.Object], harness.Activities.Object, harness.QueueAuthorization);
        var transfer = await AILiveCallsApiEndpoints.TransferAsync("theirs", new ApiAILiveCallTransfer { AgentId = "agent-2" }, Harness.Request(), harness.Authorization, [transfers.Object], harness.Activities.Object, harness.QueueAuthorization);
        var profile = await AILiveCallsApiEndpoints.SwitchProfileAsync("theirs", new ApiAILiveCallProfile { ProfileId = "profile-2" }, Harness.Request(), harness.Authorization, [harness.Supervision.Object], harness.Activities.Object, harness.QueueAuthorization);
        var end = await AILiveCallsApiEndpoints.EndAsync("theirs", Harness.Request(), harness.Authorization, [harness.Supervision.Object], harness.Activities.Object, harness.QueueAuthorization);

        // Assert
        Assert.Equal(403, Status(note.Result));
        Assert.Equal(403, Status(transfer.Result));
        Assert.Equal(403, Status(profile.Result));
        Assert.Equal(403, Status(end.Result));
        harness.Supervision.VerifyNoOtherCalls();
        transfers.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TheLiveCallsApi_LetsAScopedSupervisorEndTheirOwnCampaignsAICall()
    {
        // Arrange
        var harness = new Harness(MonitorAndIntervene());
        harness.Supervision.Setup(supervision => supervision.EndAsync("ours", It.IsAny<CancellationToken>())).ReturnsAsync(new AIVoiceCallActionResult(true, "Ended."));

        // Act
        var end = await AILiveCallsApiEndpoints.EndAsync("ours", Harness.Request(), harness.Authorization, [harness.Supervision.Object], harness.Activities.Object, harness.QueueAuthorization);

        // Assert
        Assert.IsType<Ok<ApiAILiveCallResult>>(end.Result);
    }

    [Fact]
    public async Task TheList_HoldsOnlyTheSupervisorsLiveAICalls_AndEveryLiveOneWithMonitorEveryAICall()
    {
        // Arrange
        await using var database = await CreateDatabaseAsync();

        // Act
        var scoped = await ListAsync(database, new Harness(MonitorAndIntervene()), Harness.Request());
        var all = await ListAsync(database, new Harness([.. MonitorAndIntervene(), ContactCenterPermissions.MonitorAllAICalls.Name]), Harness.Request());

        // Assert
        Assert.Equal(["ours"], scoped.Calls);
        Assert.Equal(["ours", "theirs", "unscoped"], all.Calls);
    }

    [Fact]
    public async Task AServerKey_ListsEveryLiveAICall_WithMonitorEveryAICall_AndIsToldWhenItLacksIt()
    {
        // Arrange: a key has no supervisor profile, so no campaign is its own.
        await using var database = await CreateDatabaseAsync();

        // Act
        var without = await ListAsync(database, new Harness(MonitorAndIntervene()), Harness.KeyRequest());
        var with = await ListAsync(database, new Harness([.. MonitorAndIntervene(), ContactCenterPermissions.MonitorAllAICalls.Name]), Harness.KeyRequest());

        // Assert
        Assert.Equal(403, without.Problem?.StatusCode);
        Assert.Contains("Monitor every AI call, whatever its campaign", without.Problem.ProblemDetails.Detail, StringComparison.Ordinal);
        Assert.Equal(["ours", "theirs", "unscoped"], with.Calls);
    }

    [Fact]
    public async Task AServerKey_WithoutMonitorEveryAICall_IsToldWhyItCantEndACall()
    {
        // Arrange
        var harness = new Harness(MonitorAndIntervene());

        // Act
        var end = await AILiveCallsApiEndpoints.EndAsync("ours", Harness.KeyRequest(), harness.Authorization, [harness.Supervision.Object], harness.Activities.Object, harness.QueueAuthorization);

        // Assert
        Assert.Contains("Monitor every AI call, whatever its campaign", Assert.IsType<ProblemHttpResult>(end.Result).ProblemDetails.Detail, StringComparison.Ordinal);
        harness.Supervision.VerifyNoOtherCalls();
    }

    private static async Task<CalendarTestHarness> CreateDatabaseAsync()
    {
        var database = await CalendarTestHarness.CreateAsync(
            createSchema: OrphanedActivityRecoveryServiceTests.CreateActivityIndexTableAsync,
            indexProviders: [new OmnichannelActivityIndexProvider()],
            collections: [OmnichannelConstants.CollectionName]);
        var harness = new Harness([]);

        await database.RunAsync(async services =>
        {
            foreach (var id in new[] { "ours", "theirs", "unscoped", "ended", "theirs-ended" })
            {
                await services.GetRequiredService<YesSqlSession>().SaveAsync(harness.Activity(id), collection: OmnichannelConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
            }
        });

        return database;
    }

    private static async Task<(string[] Calls, ProblemHttpResult Problem)> ListAsync(CalendarTestHarness database, Harness harness, HttpContext httpContext)
    {
        var result = await database.RunAsync(
            services => AILiveCallsApiEndpoints.ListAsync(httpContext, harness.Authorization, services.GetRequiredService<YesSqlSession>(), Harness.Clock, harness.QueueAuthorization),
            commit: false);

        return result.Result is Ok<IReadOnlyList<ApiAILiveCall>> calls
            ? ([.. calls.Value.Select(call => call.ActivityId).Order(StringComparer.Ordinal)], null)
            : (null, Assert.IsType<ProblemHttpResult>(result.Result));
    }

    private static string[] MonitorAndIntervene()
        => [ContactCenterPermissions.MonitorContactCenter.Name, ContactCenterPermissions.InterveneInCalls.Name];

    private static int Status(IResult result)
        => result switch
        {
            IStatusCodeHttpResult { StatusCode: { } code } => code,
            ForbidHttpResult => 403,
            _ => 0,
        };

    private sealed class Harness
    {
        private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

        private readonly Dictionary<string, OmnichannelActivity> _activities = new(StringComparer.Ordinal);

        public Harness(IEnumerable<string> permissions)
        {
            Authorization = new GrantingAuthorizationService(permissions);

            Agents.Setup(manager => manager.FindByUserIdAsync(SupervisorId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AgentProfile { ItemId = "agent-1", UserId = SupervisorId, AllowedCampaignIds = ["campaign-a"] });
            QueueAuthorization = new SupervisorQueueAuthorizationService(Authorization, Agents.Object);

            Add("ours", "campaign-a", live: true);
            Add("theirs", "campaign-b", live: true);
            Add("unscoped", null, live: true);
            Add("ended", "campaign-a", live: false);
            Add("theirs-ended", "campaign-b", live: false);

            Activities.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => _activities.GetValueOrDefault(id));
            Prompts.Setup(store => store.GetPromptsAsync(It.IsAny<string>())).ReturnsAsync(
            [
                new AIChatSessionPrompt { Role = ChatRole.User, Content = "My card number is on file.", CreatedUtc = _now.AddMinutes(-30) },
            ]);
            Antiforgery.Setup(antiforgery => antiforgery.ValidateRequestAsync(It.IsAny<HttpContext>())).Returns(Task.CompletedTask);
        }

        public static IClock Clock { get; } = Mock.Of<IClock>(clock => clock.UtcNow == _now);

        public IAuthorizationService Authorization { get; }

        public ISupervisorQueueAuthorizationService QueueAuthorization { get; }

        public Mock<IAgentProfileManager> Agents { get; } = new();

        public Mock<IOmnichannelActivityStore> Activities { get; } = new();

        public Mock<IAIChatSessionPromptStore> Prompts { get; } = new();

        public Mock<IAntiforgery> Antiforgery { get; } = new();

        public Mock<IAIVoiceCallSupervision> Supervision { get; } = new(MockBehavior.Strict);

        public Mock<IContactCenterPhoneCallSupervisionService> PhoneCalls { get; } = new(MockBehavior.Strict);

        public OmnichannelActivity Activity(string id) => _activities[id];

        public static DefaultHttpContext Request()
            => new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, SupervisorId), new Claim(ClaimTypes.Name, "supervisor")], "test")),
            };

        public static DefaultHttpContext KeyRequest()
            => new()
            {
                User = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-1", Name = "Dialer", Kind = AIApiKeyKind.Server, Scopes = [AIApiKeys.Scopes.Calls] }, []),
            };

        private void Add(string id, string campaignId, bool live)
        {
            _activities[id] = new OmnichannelActivity
            {
                ItemId = id,
                CampaignId = campaignId,
                AISessionId = "session-" + id,
                Channel = OmnichannelConstants.Channels.Phone,
                InteractionType = ActivityInteractionType.Automated,
                Status = live ? ActivityStatus.InProgress : ActivityStatus.Completed,
            };

            _activities[id].Put(new AILiveCall { ProviderName = "Test", ProviderCallId = "call-" + id });
        }
    }

    private sealed class GrantingAuthorizationService : IAuthorizationService
    {
        private readonly HashSet<string> _granted;

        public GrantingAuthorizationService(IEnumerable<string> granted)
        {
            _granted = new HashSet<string>(granted, StringComparer.Ordinal);
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(requirements.OfType<PermissionRequirement>().All(requirement => _granted.Contains(requirement.Permission.Name))
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());
    }
}
