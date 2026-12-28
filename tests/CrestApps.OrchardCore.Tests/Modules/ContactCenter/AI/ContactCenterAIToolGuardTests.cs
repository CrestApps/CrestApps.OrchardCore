using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.AI.Agents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AI;

/// <summary>
/// Every Contact Center AI tool is for a supervisor, shows a caller who oversees nothing nothing, and returns a bounded
/// answer.
/// </summary>
public sealed class ContactCenterAIToolGuardTests
{
    private const string QueueId = "q-support";
    private const string ActivityId = "act-1";

    public static TheoryData<string> ToolNames =>
    [
        ExplainAgentNoCallsTool.ToolName,
        QueueInventoryTool.ToolName,
        DispatchDiagnosticsTool.ToolName,
        DecisionLogTool.ToolName,
        ExplainActivityTool.ToolName,
        ListConfigurationTool.ToolName,
        AgentRosterTool.ToolName,
        StuckWorkTool.ToolName,
    ];

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task ACallerWithoutTheSupervisorPermission_IsRefused(string toolName)
    {
        // Arrange: everything exists and everything is overseen, so only the permission is missing.
        var person = OversightHost().WithoutPermission(ContactCenterPermissions.MonitorContactCenter);
        var visitor = OversightHost(new ClaimsPrincipal(new ClaimsIdentity())).WithoutPermission(ContactCenterPermissions.MonitorContactCenter);

        // Act
        var personDecision = await person.DecideAsync(toolName, ("agent", "maria"), ("activityId", ActivityId));
        var visitorDecision = await visitor.DecideAsync(toolName, ("agent", "maria"), ("activityId", ActivityId));
        var supervisorDecision = await OversightHost().DecideAsync(toolName, ("agent", "maria"), ("activityId", ActivityId));

        // Assert
        Assert.False(personDecision.IsAllowed);
        Assert.False(visitorDecision.IsAllowed);
        Assert.True(supervisorDecision.IsAllowed, supervisorDecision.Reason);
    }

    [Theory]
    [InlineData(QueueInventoryTool.ToolName)]
    [InlineData(DispatchDiagnosticsTool.ToolName)]
    [InlineData(DecisionLogTool.ToolName)]
    [InlineData(AgentRosterTool.ToolName)]
    [InlineData(StuckWorkTool.ToolName)]
    public void AToolThatLists_DeclaresTheSupervisorPermission(string toolName)
    {
        AIToolAccessTestServices.AssertNeeds(ContactCenterPermissions.MonitorContactCenter, toolName);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void ATool_IsARead_UnlessItReachesOutsideTheSite(string toolName)
    {
        // Act
        Assert.True(AIAgentRosterTests.RegisteredTools.TryGetTool(toolName, out var tool), toolName);

        // Assert: the dialer's compliance gate sends the contact's number to the do-not-call registries.
        Assert.Equal(toolName == ExplainActivityTool.ToolName ? AIToolKind.External : AIToolKind.Read, tool.Kind);
        Assert.Equal(toolName == ExplainActivityTool.ToolName, tool.RequiresApproval);
    }

    [Theory]
    [InlineData(ExplainAgentNoCallsTool.ToolName)]
    [InlineData(ExplainActivityTool.ToolName)]
    public async Task AToolAboutOneRecord_WhenNoPolicyHandedItOne_ShowsNothing(string toolName)
    {
        // Arrange: the record exists, but the call did not go through the rule that checks who may see it.
        var host = OversightHost();

        // Act
        var result = await Create(toolName).InvokeAsync(host.Arguments(("agent", "maria"), ("activityId", ActivityId)), TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("{\"error\":", Assert.IsType<string>(result), StringComparison.Ordinal);
    }

    /// <summary>
    /// Who oversees what is decided by the agent entitlement record, with the real service of the live dashboard. An API key
    /// has none, and an administrator may have none.
    /// </summary>
    [Theory]
    [InlineData("apikey:key-1", true)]
    [InlineData(ContactCenterToolHost.SupervisorId, false)]
    public async Task ACallerWithoutAnEntitlementRecord_HoldsEveryPermissionAndOverseesNothing(string callerId, bool isApiKey)
    {
        // Arrange
        Claim[] claims = isApiKey
            ? [new Claim(ClaimTypes.NameIdentifier, callerId), new Claim("crestapps_api_key", "key-1")]
            : [new Claim(ClaimTypes.NameIdentifier, callerId)];
        var host = OversightHost(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))).WithRealOversight();

        // Act
        var agent = await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", "maria"));
        var activity = await host.DecideAsync(ExplainActivityTool.ToolName, ("activityId", ActivityId));
        var inventory = await host.RunAsync(new QueueInventoryTool());
        var dispatch = await host.RunAsync(new DispatchDiagnosticsTool());
        var roster = await host.RunAsync(new AgentRosterTool());
        var configuration = await host.RunAsync(new ListConfigurationTool());

        // Assert
        Assert.False(agent.IsAllowed);
        Assert.False(activity.IsAllowed);
        Assert.Contains("don't oversee any", inventory.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Contains("don't oversee any", dispatch.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, roster.GetProperty("totalAgents").GetInt32());
        Assert.Equal(0, configuration.GetProperty("queues").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ASupervisorWithAnEntitlementRecord_OverseesTheQueuesOnIt()
    {
        // Arrange
        var host = OversightHost(supervisorQueueIds: [QueueId]).WithRealOversight();

        // Act
        var agent = await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", "maria"));
        var activity = await host.DecideAsync(ExplainActivityTool.ToolName, ("activityId", ActivityId));

        // Assert
        Assert.True(agent.IsAllowed, agent.Reason);
        Assert.True(activity.IsAllowed, activity.Reason);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void Tool_DescribesItselfWithAValidSchemaForTheModel(string toolName)
    {
        // Act
        var tool = Create(toolName);

        // Assert
        Assert.Equal(toolName, tool.Name);
        Assert.StartsWith("contactCenter", tool.Name, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Contains("Answer only from", tool.Description, StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Object, tool.JsonSchema.ValueKind);
        Assert.False(tool.JsonSchema.GetProperty("additionalProperties").GetBoolean());
    }

    [Fact]
    public async Task InvokeAsync_WhenTheAnswerIsTooLarge_AsksTheManagerToNarrowTheQuestionInsteadOfFloodingTheModel()
    {
        // Arrange
        var host = new ContactCenterToolHost();

        // Act
        var result = await host.RunAsync(new OversizedTool());

        // Assert
        Assert.Contains("narrower filter", result.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Limit_KeepsTheFirstRowsAndSaysHowManyThereWere()
    {
        // Act
        var list = ContactCenterAIToolBase.Limit(Enumerable.Range(1, 100));

        // Assert
        Assert.Equal(100, list.Total);
        Assert.True(list.Truncated);
        Assert.Equal(ContactCenterAIToolBase.MaxListItems, list.Items.Count);
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Utc)]
    public void Utc_WhenTheTimeIsNotLocal_WritesItAsItIsStored(DateTimeKind kind)
    {
        // Arrange: a time read from an index row has no kind. Taking it for local time moves it by the server's offset,
        // which shows on any server whose clock is not on UTC.
        var stored = new DateTime(2026, 11, 6, 18, 0, 0, kind);

        // Act
        var text = ContactCenterAIToolBase.Utc(stored);

        // Assert
        Assert.Equal("2026-11-06T18:00:00Z", text);
    }

    [Fact]
    public void Utc_WhenTheTimeIsLocal_ConvertsItToUtc()
    {
        // Arrange
        var local = new DateTime(2026, 11, 6, 18, 0, 0, DateTimeKind.Local);

        // Act
        var text = ContactCenterAIToolBase.Utc(local);

        // Assert
        Assert.Equal(local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), text);
        Assert.Null(ContactCenterAIToolBase.Utc(null));
    }

    // One queue with one agent signed in to it and one activity in it.
    private static ContactCenterToolHost OversightHost(ClaimsPrincipal caller = null, params string[] supervisorQueueIds)
    {
        var maria = ContactCenterToolHost.Agent("maria", "maria", AgentPresenceStatus.Available, QueueId);
        AgentProfile[] agents = supervisorQueueIds.Length == 0
            ? [maria]
            : [maria, new AgentProfile { ItemId = "lead", UserId = ContactCenterToolHost.SupervisorId, UserName = "lead", AllowedQueueIds = [.. supervisorQueueIds] }];
        var queue = new ActivityQueue { ItemId = QueueId, Name = "Support", Enabled = true };
        var host = new ContactCenterToolHost(caller);

        host.WithAvailability(agents, [], new Dictionary<string, int>(), queues: [queue]);
        host.WithAgents(agents);

        var activities = new Mock<IOmnichannelActivityManager>();
        activities
            .Setup(manager => manager.FindByIdAsync(ActivityId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelActivity { ItemId = ActivityId });

        var items = new Mock<IQueueItemManager>();
        items
            .Setup(manager => manager.FindByActivityIdAsync(ActivityId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueueItem { ItemId = "item-1", ActivityItemId = ActivityId, QueueId = QueueId });

        host.Services.AddSingleton(activities.Object);
        host.Services.AddSingleton(items.Object);

        return host;
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            ExplainAgentNoCallsTool.ToolName => new ExplainAgentNoCallsTool(),
            QueueInventoryTool.ToolName => new QueueInventoryTool(),
            DispatchDiagnosticsTool.ToolName => new DispatchDiagnosticsTool(),
            DecisionLogTool.ToolName => new DecisionLogTool(),
            ExplainActivityTool.ToolName => new ExplainActivityTool(),
            ListConfigurationTool.ToolName => new ListConfigurationTool(),
            AgentRosterTool.ToolName => new AgentRosterTool(),
            StuckWorkTool.ToolName => new StuckWorkTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName)),
        };

    private sealed class OversizedTool : ContactCenterAIToolBase
    {
        public override string Name => "contactCenterOversized";

        public override string Description => "Returns far too much.";

        public override JsonElement JsonSchema { get; } = Schema("""{ "type": "object", "properties": {} }""");

        protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
            => Task.FromResult<object>(new { rows = new string('x', MaxResultCharacters + 1) });
    }
}
