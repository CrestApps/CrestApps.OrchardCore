using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// A saved agreement is told to every agreement observer, so a feature that extends agreements, such as Agreements
/// Billing, keeps in step without registering rules of its own for agreements.
/// </summary>
public sealed class AgreementObserversHandlerTests
{
    [Fact]
    public async Task UpdatedAsync_TellsEveryObserver_EvenWhenOneFails()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "agreement-1" };
        var listening = new ListeningObserver();
        var services = new ServiceCollection()
            .AddSingleton<IAgreementObserver, FailingObserver>()
            .AddSingleton<IAgreementObserver>(listening)
            .BuildServiceProvider();
        var handler = new AgreementObserversHandler(services, NullLogger<AgreementObserversHandler>.Instance);

        // Act
        await handler.UpdatedAsync(new UpdatedContext<Agreement>(agreement), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["agreement-1"], listening.Updated);
    }

    private sealed class FailingObserver : QuietObserver
    {
        public override Task OnUpdatedAsync(Agreement agreement, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Broken");
    }

    private sealed class ListeningObserver : QuietObserver
    {
        public List<string> Updated { get; } = [];

        public override Task OnUpdatedAsync(Agreement agreement, CancellationToken cancellationToken = default)
        {
            Updated.Add(agreement.ItemId);

            return Task.CompletedTask;
        }
    }

    private abstract class QuietObserver : IAgreementObserver
    {
        public Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public abstract Task OnUpdatedAsync(Agreement agreement, CancellationToken cancellationToken = default);
    }
}
