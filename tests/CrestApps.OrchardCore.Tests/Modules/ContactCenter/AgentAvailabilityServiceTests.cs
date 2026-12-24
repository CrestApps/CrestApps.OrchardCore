using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

public sealed class AgentAvailabilityServiceTests
{
    private static readonly DateTime _now = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ListForQueueAsync_WhenProfileHasNoSession_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        var service = CreateService([agent], []);

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(availability);
    }

    [Fact]
    public async Task GetAsync_WhenLastConnectionDisconnected_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.AllowedQueueIds = ["q1"];
        agent.QueueIds = ["q1"];
        var session = CreateSession(isOnline: false, connectionCount: 0, _now);
        var service = CreateService([agent], [session]);

        // Act
        var availability = await service.GetAsync("a1", "q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    [Fact]
    public async Task GetAsync_WhenHeartbeatIsRefreshed_ReturnsAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.AllowedQueueIds = ["q1"];
        agent.QueueIds = ["q1"];
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session]);

        // Act
        var availability = await service.GetAsync("a1", "q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(availability);
        Assert.Equal(_now, availability.LastHeartbeatUtc);
    }

    [Theory]
    [InlineData(AgentPresenceStatus.Busy)]
    [InlineData(AgentPresenceStatus.WrapUp)]
    public async Task GetAsync_WhenAgentIsNotAvailable_ReturnsNoAvailability(AgentPresenceStatus presenceStatus)
    {
        // Arrange
        var agent = CreateAgent();
        agent.AllowedQueueIds = ["q1"];
        agent.QueueIds = ["q1"];
        agent.PresenceStatus = presenceStatus;
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session]);

        // Act
        var availability = await service.GetAsync("a1", "q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    [Fact]
    public async Task GetAsync_WhenAgentLacksQueueEntitlement_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.QueueIds = ["q1"];
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session]);

        // Act
        var availability = await service.GetAsync("a1", "q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    [Theory]
    [InlineData(91, "q1", 0)]
    [InlineData(0, "q2", 0)]
    [InlineData(0, "q1", 1)]
    public async Task GetAsync_WhenCanonicalRequirementFails_ReturnsNoAvailability(
        int heartbeatAgeSeconds,
        string sessionQueueId,
        int activeInteractionCount)
    {
        // Arrange
        var agent = CreateAgent();
        agent.AllowedQueueIds = ["q1"];
        agent.QueueIds = ["q1"];
        var session = CreateSession(
            isOnline: true,
            connectionCount: 1,
            _now.AddSeconds(-heartbeatAgeSeconds));
        session.QueueIds = [sessionQueueId];
        var service = CreateService(
            [agent],
            [session],
            new Dictionary<string, int> { ["a1"] = activeInteractionCount });

        // Act
        var availability = await service.GetAsync("a1", "q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    public async Task ListForQueueAsync_WhenSessionIsOfflineOrDisconnected_ReturnsNoAvailability(
        bool isOnline,
        int connectionCount)
    {
        // Arrange
        var agent = CreateAgent();
        var session = CreateSession(isOnline, connectionCount, _now);
        var service = CreateService([agent], [session]);

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(availability);
    }

    [Fact]
    public async Task ListForQueueAsync_WhenHeartbeatIsStale_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now.AddSeconds(-91));
        var service = CreateService([agent], [session]);

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(availability);
    }

    [Fact]
    public async Task ListForQueueAsync_WhenSessionIsLiveAndAgentHasCapacity_ReturnsCanonicalAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.MaxConcurrentInteractions = 2;
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session], new Dictionary<string, int> { ["a1"] = 1 });

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        var result = Assert.Single(availability);
        Assert.Same(agent, result.Agent);
        Assert.Equal(_now, result.LastHeartbeatUtc);
        Assert.Equal(1, result.ActiveInteractionCount);
        Assert.Equal(1, result.RemainingCapacity);
    }

    [Fact]
    public async Task ListForQueueAsync_WhenAgentHasNoRemainingCapacity_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session], new Dictionary<string, int> { ["a1"] = 1 });

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(availability);
    }

    [Fact]
    public async Task ListForQueueAsync_WhenSessionDidNotOptIntoQueue_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        session.QueueIds = ["q2"];
        var service = CreateService([agent], [session]);

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(availability);
    }

    [Fact]
    public async Task ListForQueueAsync_WhenAgentWithSpareCapacityIsOnAVoiceCall_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.MaxConcurrentInteractions = 3;
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService(
            [agent],
            [session],
            new Dictionary<string, int> { ["a1"] = 1 },
            [CreateInteraction(InteractionChannel.Voice, InteractionStatus.Connected)]);

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(availability);
    }

    [Fact]
    public async Task ListForQueueAsync_WhenAgentWithSpareCapacityIsOnAChat_ReturnsAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.MaxConcurrentInteractions = 3;
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService(
            [agent],
            [session],
            new Dictionary<string, int> { ["a1"] = 1 },
            [CreateInteraction(InteractionChannel.Chat, InteractionStatus.Connected)]);

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        var result = Assert.Single(availability);
        Assert.Equal(2, result.RemainingCapacity);
    }

    [Fact]
    public async Task GetAsync_WhenAgentWithSpareCapacityIsOnAVoiceCall_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.AllowedQueueIds = ["q1"];
        agent.QueueIds = ["q1"];
        agent.MaxConcurrentInteractions = 3;
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService(
            [agent],
            [session],
            new Dictionary<string, int> { ["a1"] = 1 },
            [CreateInteraction(InteractionChannel.Voice, InteractionStatus.Held)]);

        // Act
        var availability = await service.GetAsync("a1", "q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    [Fact]
    public async Task GetForDirectAsync_WhenAgentWithSpareCapacityIsOnAVoiceCall_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateAgent();
        agent.MaxConcurrentInteractions = 3;
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService(
            [agent],
            [session],
            new Dictionary<string, int> { ["a1"] = 1 },
            [CreateInteraction(InteractionChannel.Voice, InteractionStatus.Ringing)]);

        // Act
        var availability = await service.GetForDirectAsync("a1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    private static Interaction CreateInteraction(InteractionChannel channel, InteractionStatus status)
    {
        var interaction = new Interaction
        {
            ItemId = "i1",
            Channel = channel,
            AgentId = "a1",
        };

        interaction.RestorePersistedStatus(status);

        return interaction;
    }

    // Regression: an agent set to Available whose soft phone never registered (a dismissed microphone prompt, a tab
    // whose sign-in lapsed) was still handed answered dialer calls. The agent leg had nowhere to ring and the customer
    // was hung up on, so routing must pass over an agent a voice provider says has no phone open.
    [Fact]
    public async Task GetForQueueAsync_WhenProviderSaysNoPhoneOpen_PassesTheAgentOver()
    {
        // Arrange
        var agent = CreateSignedInAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session], phoneStatus: new FixedPhoneStatus(false));

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(availability);
    }

    [Fact]
    public async Task GetForQueueAsync_WhenProviderSaysPhoneIsOpen_RoutesTheAgent()
    {
        // Arrange
        var agent = CreateSignedInAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session], phoneStatus: new FixedPhoneStatus(true));

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(availability);
    }

    // A tenant whose voice provider cannot tell where phones are (not configured, or a provider without the check) must
    // route exactly as before the check existed.
    [Fact]
    public async Task GetForQueueAsync_WhenNoProviderCanTell_RoutesTheAgentAsBefore()
    {
        // Arrange
        var agent = CreateSignedInAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session], phoneStatus: new FixedPhoneStatus(null));

        // Act
        var availability = await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(availability);
    }

    [Fact]
    public async Task GetAsync_WhenProviderSaysNoPhoneOpen_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateSignedInAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session], phoneStatus: new FixedPhoneStatus(false));

        // Act
        var availability = await service.GetAsync("a1", "q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    // A direct call or a transfer to an agent with no phone open would ring nowhere as well.
    [Fact]
    public async Task GetForDirectAsync_WhenProviderSaysNoPhoneOpen_ReturnsNoAvailability()
    {
        // Arrange
        var agent = CreateSignedInAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var service = CreateService([agent], [session], phoneStatus: new FixedPhoneStatus(false));

        // Act
        var availability = await service.GetForDirectAsync("a1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(availability);
    }

    // The provider is asked only for agents who pass every other check, since routing asks several times a second.
    [Fact]
    public async Task GetForQueueAsync_WhenAgentFailsAnotherCheck_DoesNotAskThePhoneStatus()
    {
        // Arrange
        var agent = CreateSignedInAgent();
        var session = CreateSession(isOnline: false, connectionCount: 0, _now);
        var phoneStatus = new FixedPhoneStatus(false);
        var service = CreateService([agent], [session], phoneStatus: phoneStatus);

        // Act
        await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, phoneStatus.Calls);
    }

    // The warning names the agent so the log explains why they get no calls, but routing asks on every pass, so it is
    // said once per interval rather than several times a second.
    [Fact]
    public async Task GetForQueueAsync_WhenNoPhoneOpenOnEveryPass_WarnsOnce()
    {
        // Arrange
        var agent = CreateSignedInAgent();
        var session = CreateSession(isOnline: true, connectionCount: 1, _now);
        var logger = new CapturingLogger();
        var service = CreateService([agent], [session], phoneStatus: new FixedPhoneStatus(false), logger: logger);

        // Act
        await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);
        await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);
        await service.GetForQueueAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        var warning = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("'a1'", warning.Message, StringComparison.Ordinal);
        Assert.Contains("no phone", warning.Message, StringComparison.Ordinal);
    }

    private static AgentProfile CreateSignedInAgent()
    {
        var agent = CreateAgent();
        agent.AllowedQueueIds = ["q1"];
        agent.QueueIds = ["q1"];

        return agent;
    }

    private sealed class FixedPhoneStatus : IAgentPhoneStatusService
    {
        private readonly bool? _open;

        public FixedPhoneStatus(bool? open)
        {
            _open = open;
        }

        public int Calls { get; private set; }

        public Task<bool?> HasOpenPhoneAsync(string userId, CancellationToken cancellationToken = default)
        {
            Calls++;

            return Task.FromResult(_open);
        }
    }

    private sealed class CapturingLogger : ILogger<AgentAvailabilityService>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    private static AgentAvailabilityService CreateService(
        IReadOnlyCollection<AgentProfile> agents,
        IReadOnlyCollection<AgentSession> sessions,
        Dictionary<string, int> activeCounts = null,
        IReadOnlyCollection<Interaction> activeInteractions = null,
        IAgentPhoneStatusService phoneStatus = null,
        ILogger<AgentAvailabilityService> logger = null)
    {
        var agentManager = new Mock<IAgentProfileManager>();
        agentManager
            .Setup(manager => manager.GetAvailableForQueueAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(agents);
        agentManager
            .Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string agentId, CancellationToken _) => agents.FirstOrDefault(agent => agent.ItemId == agentId));

        var sessionManager = new Mock<IAgentSessionManager>();
        sessionManager
            .Setup(manager => manager.GetByUserIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sessions);
        sessionManager
            .Setup(manager => manager.FindByUserIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => sessions.FirstOrDefault(session => session.UserId == userId));

        var interactionManager = new Mock<IInteractionManager>();
        interactionManager
            .Setup(manager => manager.CountActiveByAgentIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeCounts ?? new Dictionary<string, int>());
        interactionManager
            .Setup(manager => manager.CountActiveByAgentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string agentId, CancellationToken _) =>
                activeCounts is not null && activeCounts.TryGetValue(agentId, out var count) ? count : 0);
        interactionManager
            .Setup(manager => manager.GetActiveByAgentIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<string> agentIds, CancellationToken _) =>
                (activeInteractions ?? []).Where(interaction => agentIds.Contains(interaction.AgentId)).ToArray());

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(_now);

        return new AgentAvailabilityService(
            agentManager.Object,
            sessionManager.Object,
            interactionManager.Object,
            Options.Create(new AgentAvailabilityOptions()),
            clock.Object,
            phoneStatus ?? new AgentPhoneStatusService([]),
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new ShellSettings { Name = "Default" },
            logger ?? NullLogger<AgentAvailabilityService>.Instance);
    }

    private static AgentProfile CreateAgent()
    {
        return new AgentProfile
        {
            ItemId = "a1",
            UserId = "u1",
            PresenceStatus = AgentPresenceStatus.Available,
            MaxConcurrentInteractions = 1,
        };
    }

    private static AgentSession CreateSession(bool isOnline, int connectionCount, DateTime heartbeatUtc)
    {
        return new AgentSession
        {
            ItemId = "s1",
            UserId = "u1",
            IsOnline = isOnline,
            ConnectionIds = Enumerable.Range(1, connectionCount).Select(index => $"c{index}").ToList(),
            QueueIds = ["q1"],
            LastHeartbeatUtc = heartbeatUtc,
        };
    }
}
