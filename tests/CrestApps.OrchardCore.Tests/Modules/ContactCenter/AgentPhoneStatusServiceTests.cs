using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

// The agent bar's "no phone open" warning, routing and the agent availability report read one answer, so an agent warned
// that no phone is open is exactly an agent routing gives no calls to, and the report says why.
public sealed class AgentPhoneStatusServiceTests
{
    [Fact]
    public async Task HasOpenPhoneAsync_WhenAnyProviderSaysOpen_ReturnsTrue()
    {
        // Arrange
        var service = new AgentPhoneStatusService([new FixedProvider(false), new FixedProvider(null), new FixedProvider(true)]);

        // Act
        var open = await service.HasOpenPhoneAsync("user-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(open);
    }

    [Fact]
    public async Task HasOpenPhoneAsync_WhenOneSaysNoneAndNoneSaysOpen_ReturnsFalse()
    {
        // Arrange
        var service = new AgentPhoneStatusService([new FixedProvider(null), new FixedProvider(false)]);

        // Act
        var open = await service.HasOpenPhoneAsync("user-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(open);
    }

    [Fact]
    public async Task HasOpenPhoneAsync_WhenNoProviderCanTell_ReturnsNull()
    {
        // Arrange
        var service = new AgentPhoneStatusService([new FixedProvider(null)]);

        // Act
        var open = await service.HasOpenPhoneAsync("user-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(open);
    }

    [Fact]
    public async Task HasOpenPhoneAsync_WhenNoProviderIsRegistered_ReturnsNull()
    {
        // Arrange
        var service = new AgentPhoneStatusService([]);

        // Act
        var open = await service.HasOpenPhoneAsync("user-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(open);
    }

    // The report explains an agent with the same gate routing applies: a definite "no phone open" is a reason, and an
    // unknown answer is not.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(null, false)]
    public void Evaluate_ReportsNoPhoneOpenOnlyWhenAProviderSaysSo(bool? phoneOpen, bool expected)
    {
        // Arrange
        var now = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);
        var agent = new AgentProfile
        {
            ItemId = "a1",
            UserId = "u1",
            PresenceStatus = AgentPresenceStatus.Available,
            AllowedQueueIds = ["q1"],
            QueueIds = ["q1"],
            MaxConcurrentInteractions = 1,
        };
        var session = new AgentSession
        {
            UserId = "u1",
            IsOnline = true,
            ConnectionIds = ["c1"],
            QueueIds = ["q1"],
            LastHeartbeatUtc = now,
        };

        // Act
        var gate = AgentRoutingEligibility.Evaluate(agent, session, "q1", 0, now.AddMinutes(-1), phoneOpen);

        // Assert
        Assert.Equal(expected, (gate & AgentRoutingIneligibility.NoPhoneOpen) != 0);
        Assert.Equal(expected ? AgentRoutingIneligibility.NoPhoneOpen : AgentRoutingIneligibility.None, gate);
    }

    private sealed class FixedProvider : IAgentPhoneStatusProvider
    {
        private readonly bool? _open;

        public FixedProvider(bool? open)
        {
            _open = open;
        }

        public Task<bool?> HasOpenPhoneAsync(string userId, CancellationToken cancellationToken = default)
            => Task.FromResult(_open);
    }
}
