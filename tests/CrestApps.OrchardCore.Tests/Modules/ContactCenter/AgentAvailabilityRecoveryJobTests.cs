using System.Reflection;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

public sealed class AgentAvailabilityRecoveryJobTests
{
    [Fact]
    public async Task ExecuteAsync_InvokesTenantRecoveryServiceWithABudgetedToken()
    {
        // Arrange
        var capturedToken = CancellationToken.None;
        var recoveryService = new Mock<IAgentAvailabilityRecoveryService>();
        recoveryService
            .Setup(service => service.RecoverAsync(It.IsAny<CancellationToken>()))
            .Callback<CancellationToken>(token => capturedToken = token)
            .ReturnsAsync(2);
        var services = new ServiceCollection();
        services.AddSingleton(recoveryService.Object);
        services.AddSingleton(new Mock<ILogger<AgentAvailabilityRecoveryJob>>().Object);
        await using var serviceProvider = services.BuildServiceProvider();

        // Act
        await new AgentAvailabilityRecoveryJob()
            .RunAsync(serviceProvider, TestContext.Current.CancellationToken);

        // Assert
        recoveryService.Verify(
            service => service.RecoverAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        // The recovery pass must run under the run-budget token (a linked token that cancels at the wall-clock
        // deadline), not the raw shutdown token, so a slow pass cannot outlive its distributed lock.
        Assert.True(capturedToken.CanBeCanceled);
        Assert.NotEqual(TestContext.Current.CancellationToken, capturedToken);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTenantShutdownCancels_PropagatesCancellation()
    {
        // Arrange
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync();
        var recoveryService = new Mock<IAgentAvailabilityRecoveryService>();
        recoveryService
            .Setup(service => service.RecoverAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cancellationSource.Token));
        var services = new ServiceCollection();
        services.AddSingleton(recoveryService.Object);
        services.AddSingleton(new Mock<ILogger<AgentAvailabilityRecoveryJob>>().Object);
        await using var serviceProvider = services.BuildServiceProvider();

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new AgentAvailabilityRecoveryJob()
                .RunAsync(serviceProvider, cancellationSource.Token));
    }

    [Fact]
    public void JobMetadata_RunBudget_StaysBelowLockExpiration_WhichHasSafeMarginAboveSchedule()
    {
        // Arrange
        // Self-overlap across nodes is prevented by bounding each run to a wall-clock budget strictly below the
        // distributed-lock expiration, and by keeping that expiration above the schedule interval. Read both
        // private constants and assert the ordering: lock-expiration >= 2x schedule
        // and run-budget < lock-expiration.
        var descriptor = new JobDescriptor(AgentAvailabilityRecoveryJob.Name, typeof(AgentAvailabilityRecoveryJob));
        AgentAvailabilityRecoveryJob.Describe(descriptor);
        var lockExpiration = new AgentAvailabilityRecoveryJob().LockExpiration.TotalMilliseconds;
        var lockExpirationMilliseconds = ReadPrivateConstant("LockExpirationMilliseconds");
        var maxRunDurationMilliseconds = ReadPrivateConstant("MaxRunDurationMilliseconds");

        // Act
        const int scheduleIntervalMilliseconds = 60_000;

        // Assert
        Assert.Equal("* * * * *", descriptor.Schedule);
        Assert.Equal(lockExpirationMilliseconds, lockExpiration);
        Assert.True(
            lockExpiration >= 2 * scheduleIntervalMilliseconds,
            $"LockExpiration ({lockExpiration} ms) must be at least twice the {scheduleIntervalMilliseconds} ms schedule interval.");
        Assert.True(
            maxRunDurationMilliseconds < lockExpirationMilliseconds,
            $"MaxRunDuration ({maxRunDurationMilliseconds} ms) must stay below LockExpiration ({lockExpirationMilliseconds} ms) so a run cannot outlive its lock.");
    }

    private static int ReadPrivateConstant(string name)
    {
        var field = typeof(AgentAvailabilityRecoveryJob)
            .GetField(name, BindingFlags.NonPublic | BindingFlags.Static);

        return (int)field.GetRawConstantValue();
    }
}
