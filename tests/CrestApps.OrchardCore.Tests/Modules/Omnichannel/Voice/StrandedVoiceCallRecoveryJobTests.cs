using CrestApps.Core.AI;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Jobs;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Omnichannel.Automation;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Voice;

public sealed class StrandedVoiceCallRecoveryJobTests
{
    /// <summary>
    /// A model reviews each concluded call before the lock of the run is released, so after an outage a run that took them
    /// all would outlive the lock.
    /// </summary>
    [Fact]
    public async Task ManyCallsAreStranded_ARunConcludesOnlySome_AndSkipsTheLiveOnesBeforeThem()
    {
        await AutomatedActivityScanHarness.WithStoreAsync("stranded-calls", async store =>
        {
            // Arrange: twelve live calls, then twelve whose end was never reported.
            var cancellationToken = TestContext.Current.CancellationToken;
            var now = AutomatedActivityScanHarness.Now;

            await using (var session = store.CreateSession())
            {
                for (var number = 1; number <= 24; number++)
                {
                    var startedUtc = number <= 12 ? now.AddMinutes(-1) : now.AddDays(-1);

                    await session.SaveAsync(new OmnichannelActivity
                    {
                        ItemId = $"call-{number:D2}",
                        Channel = OmnichannelConstants.Channels.Phone,
                        InteractionType = ActivityInteractionType.Automated,
                        Status = ActivityStatus.InProgress,
                        CreatedUtc = startedUtc,
                        ScheduledUtc = startedUtc,
                    }, collection: OmnichannelConstants.CollectionName, cancellationToken: cancellationToken);
                }

                await session.SaveChangesAsync(cancellationToken);
            }

            var concluded = new List<string>();
            var loop = new Mock<IVoiceAgentConversationLoop>();
            loop
                .Setup(value => value.ConcludeStrandedCallAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback((string activityId, CancellationToken _) => concluded.Add(activityId))
                .ReturnsAsync(true);

            await using var services = new ServiceCollection()
                .AddLogging()
                .AddScoped(_ => store.CreateSession())
                .AddSingleton(Mock.Of<IAIChatSessionPromptStore>())
                .AddSingleton(loop.Object)
                .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == now))
                .BuildServiceProvider();
            await using var scope = services.CreateAsyncScope();

            // Act
            await new StrandedVoiceCallRecoveryJob().RunAsync(scope.ServiceProvider, cancellationToken);

            // Assert
            Assert.Equal(Enumerable.Range(13, 10).Select(number => $"call-{number:D2}"), concluded);
        });
    }
}
