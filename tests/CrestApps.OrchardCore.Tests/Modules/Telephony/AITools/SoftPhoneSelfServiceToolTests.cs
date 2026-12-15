using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.AI;
using CrestApps.OrchardCore.Telephony.Hubs;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.Telephony.AITools;

/// <summary>
/// The soft phone's self-service tools of issue #1412's part C9 act on the caller's own history and own soft phone only:
/// they read and mark the caller's own voicemails through the history store, and send a call control to the caller's
/// own open soft phones as a CallControlRequested message, which the phone runs through its own commands.
/// </summary>
public sealed class SoftPhoneSelfServiceToolTests
{
    private readonly Mock<ITelephonyInteractionStore> _store = new();
    private readonly Mock<IClientProxy> _phones = new();
    private readonly LocalLock _distributedLock = new(NullLogger<LocalLock>.Instance);
    private string _group;

    [Theory]
    [InlineData(ListMySoftPhoneHistoryTool.TheName)]
    [InlineData(MarkMyVoicemailsReadTool.TheName)]
    [InlineData(ControlMySoftPhoneCallTool.TheName)]
    public async Task Tool_RefusesACallerWhoIsNotSignedInOrMayNotUseTheSoftPhone(string toolName)
    {
        var notSignedIn = await AgentToolTestContext.InvokeAsync(Create(toolName), Build(signedIn: false), new() { ["action"] = "hangup" });
        var notAllowed = await AgentToolTestContext.InvokeAsync(Create(toolName), Build(authorize: (permission, _) => permission.Name != TelephonyPermissions.UseSoftPhone.Name), new() { ["action"] = "hangup" });

        Assert.Equal(TelephonyToolBase.NotAllowedMessage, notSignedIn);
        Assert.Equal(TelephonyToolBase.NotAllowedMessage, notAllowed);
        Assert.Empty(_store.Invocations);
        Assert.Empty(_phones.Invocations);
    }

    [Fact]
    public async Task ListMySoftPhoneHistory_ReadsTheCallersOwnHistoryWithTheUnreadCount()
    {
        _store.Setup(store => store.GetRecentAsync(AgentToolTestContext.UserId, 25, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new TelephonyInteraction { InteractionId = "vm-1", CallId = "call-1", From = "+15550100", Direction = CallDirection.Inbound, IsVoicemail = true, StartedUtc = new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc) },
            new TelephonyInteraction { InteractionId = "c-2", CallId = "call-2", To = "+15550101", Direction = CallDirection.Outbound, StartedUtc = new DateTime(2026, 11, 18, 14, 0, 0, DateTimeKind.Utc) },
        ]);
        _store.Setup(store => store.GetUnreadVoicemailCountAsync(AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListMySoftPhoneHistoryTool(), Build(), new() { ["voicemailsOnly"] = true }));

        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal("vm-1", item.GetProperty("id").GetString());
        Assert.False(item.GetProperty("read").GetBoolean());
        Assert.Equal(1, result.GetProperty("unreadVoicemails").GetInt32());
    }

    [Fact]
    public async Task MarkMyVoicemailsRead_MarksOneOfTheCallersOwnVoicemails()
    {
        _store.Setup(store => store.FindByCallIdAsync(AgentToolTestContext.UserId, "call-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TelephonyInteraction { CallId = "call-1", IsVoicemail = true });

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new MarkMyVoicemailsReadTool(), Build(), new() { ["callId"] = "call-1" }));

        Assert.Equal(1, result.GetProperty("marked").GetInt32());
        _store.Verify(store => store.MarkVoicemailReadAsync(AgentToolTestContext.UserId, "call-1", It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task MarkMyVoicemailsRead_RefusesACallThatIsNotOneOfTheCallersVoicemails()
    {
        var result = await AgentToolTestContext.InvokeAsync(new MarkMyVoicemailsReadTool(), Build(), new() { ["callId"] = "call-9" });

        Assert.StartsWith("Nothing was marked: no voicemail in your inbox", result);
        _store.Verify(store => store.MarkVoicemailReadAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ControlMySoftPhoneCall_SendsTheControlToTheCallersOwnSoftPhones()
    {
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ControlMySoftPhoneCallTool(), Build(), new()
        {
            ["action"] = "transfer",
            ["target"] = "+15550109000",
            ["mode"] = "warm",
        }));

        Assert.Equal("transfer", result.GetProperty("requested").GetString());
        Assert.Contains(AgentToolTestContext.UserId, _group);
        var call = Assert.Single(_phones.Invocations);
        Assert.Equal(SoftPhoneCallControlRequests.MessageName, call.Arguments[0]);
        var request = Assert.IsType<SoftPhoneCallControlRequest>(((object[])call.Arguments[1])[0]);
        Assert.Equal("transfer", request.Action);
        Assert.Equal("+15550109000", request.Target);
        Assert.Equal("warm", request.Mode);
    }

    [Fact]
    public async Task ControlMySoftPhoneCall_GivesEachRequestToTheFirstPhoneThatClaimsIt()
    {
        using var services = Build();
        var requests = services.GetRequiredService<SoftPhoneCallControlRequests>();

        await AgentToolTestContext.InvokeAsync(new ControlMySoftPhoneCallTool(), services, new() { ["action"] = "digits", ["digits"] = "1234" });
        await AgentToolTestContext.InvokeAsync(new ControlMySoftPhoneCallTool(), services, new() { ["action"] = "digits", ["digits"] = "1234" });

        var ids = _phones.Invocations.Select(call => Assert.IsType<SoftPhoneCallControlRequest>(((object[])call.Arguments[1])[0]).Id).ToArray();

        Assert.NotEqual(ids[0], ids[1]);
        Assert.True(await requests.ClaimAsync(AgentToolTestContext.UserId, ids[0]));
        Assert.False(await requests.ClaimAsync(AgentToolTestContext.UserId, ids[0]));
        Assert.True(await requests.ClaimAsync(AgentToolTestContext.UserId, ids[1]));
        Assert.False(await requests.ClaimAsync(AgentToolTestContext.UserId, null));
    }

    [Theory]
    [InlineData("digits", "12a")]
    [InlineData("explode", null)]
    public async Task ControlMySoftPhoneCall_RefusesAnUnknownControlOrBadDigits(string action, string digits)
    {
        var result = await AgentToolTestContext.InvokeAsync(new ControlMySoftPhoneCallTool(), Build(), new() { ["action"] = action, ["digits"] = digits });

        Assert.StartsWith("Nothing was sent:", result);
        Assert.Empty(_phones.Invocations);
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            ListMySoftPhoneHistoryTool.TheName => new ListMySoftPhoneHistoryTool(),
            MarkMyVoicemailsReadTool.TheName => new MarkMyVoicemailsReadTool(),
            _ => new ControlMySoftPhoneCallTool(),
        };

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddSingleton(_store.Object);
        services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc)));

        var clients = new Mock<IHubClients>();
        clients.Setup(value => value.Group(It.IsAny<string>())).Returns((string group) =>
        {
            _group = group;

            return _phones.Object;
        });
        var hub = new Mock<IHubContext<TelephonyHub>>();
        hub.SetupGet(value => value.Clients).Returns(clients.Object);
        _phones.Setup(proxy => proxy.SendCoreAsync(It.IsAny<string>(), It.IsAny<object[]>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        services.AddSingleton(new SoftPhoneCallControlRequests(hub.Object, _distributedLock, new ShellSettings { Name = "Default" }));

        return services.BuildServiceProvider();
    }
}
