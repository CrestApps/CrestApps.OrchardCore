using CrestApps.Core;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.AI.Chat.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// The usage service notes the running AI agent on a record before it is saved, and leaves the conversation's own profile
/// as it was.
/// </summary>
public sealed class AIAgentCompletionUsageServiceTests
{
    [Fact]
    public async Task UsageRecorded_WhileAnAgentRuns_SavesTheAgentBesideTheConversationsProfile()
    {
        // Arrange
        var store = new RecordingStore();
        var service = CreateService(store);

        // Act
        using (AIAgentUsageScope.Begin(new AIProfile { ItemId = "agent-1", Name = "research", DisplayText = "Research agent" }))
        {
            await service.UsageRecordedAsync(new AICompletionUsageRecord { ProfileId = "sales" }, TestContext.Current.CancellationToken);
        }

        // Assert
        var record = Assert.Single(store.Records);
        Assert.Equal("sales", record.ProfileId);
        Assert.NotEqual(default, record.CreatedUtc);
        Assert.True(record.TryGet<AIAgentUsage>(out var agent));
        Assert.Equal("agent-1", agent.ProfileId);
        Assert.Equal("Research agent", agent.Name);
    }

    [Fact]
    public async Task UsageRecorded_OutsideAnAgent_SavesTheRecordAsItIs()
    {
        // Arrange
        var store = new RecordingStore();

        // Act
        await CreateService(store).UsageRecordedAsync(new AICompletionUsageRecord { ProfileId = "sales" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(Assert.Single(store.Records).Has<AIAgentUsage>());
    }

    [Fact]
    public async Task UsageRecorded_WhileTheConversationsOwnProfileRuns_KeepsNoSecondCopyOfIt()
    {
        // Arrange
        var store = new RecordingStore();

        // Act
        using (AIAgentUsageScope.Begin(new AIProfile { ItemId = "sales", Name = "sales" }))
        {
            await CreateService(store).UsageRecordedAsync(new AICompletionUsageRecord { ProfileId = "sales" }, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.False(Assert.Single(store.Records).Has<AIAgentUsage>());
    }

    private static AIAgentCompletionUsageService CreateService(IAICompletionUsageStore store)
        => new(new DefaultAICompletionUsageService(store, new ServiceCollection().BuildServiceProvider(), TimeProvider.System, new HttpContextAccessor()));

    private sealed class RecordingStore : IAICompletionUsageStore
    {
        public List<AICompletionUsageRecord> Records { get; } = [];

        public Task SaveAsync(AICompletionUsageRecord record, CancellationToken cancellationToken = default)
        {
            Records.Add(record);

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AICompletionUsageRecord>> GetAsync(DateTime? startDateUtc, DateTime? endDateUtc, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AICompletionUsageRecord>>(Records);
    }
}
