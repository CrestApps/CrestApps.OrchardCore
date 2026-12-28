using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Documents;
using OrchardCore.Documents;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Tests.Core.YesSql.Upgrades;

public sealed class BackfillStateTests
{
    [Fact]
    public async Task BackfillsThatSaveAtTheSameTime_KeepEachOthersProgress()
    {
        // Arrange
        var documents = new SlowDocumentManager();
        await using var services = new ServiceCollection()
            .AddSingleton<IDistributedLock>(new KeyedDistributedLock())
            .AddSingleton<IDocumentManager<BackfillState>>(documents)
            .BuildServiceProvider();

        // Act
        await Task.WhenAll(Enumerable.Range(1, 5).Select(index => services.UpdateBackfillStateAsync<BackfillState>(state => state.Cursors[$"backfill-{index}"] = index)));

        // Assert
        var saved = await documents.GetOrCreateImmutableAsync();
        Assert.Equal([1, 2, 3, 4, 5], saved.Cursors.Values.Order());
    }

    public sealed class BackfillState : Document
    {
        public Dictionary<string, long> Cursors { get; init; } = [];
    }

    // Gives the other backfills the time to read the document before it is saved.
    private sealed class SlowDocumentManager : IDocumentManager<BackfillState>
    {
        private readonly InMemoryDocumentManager<BackfillState> _documents = new();

        public async Task<BackfillState> GetOrCreateMutableAsync(Func<Task<BackfillState>> factoryAsync = null)
        {
            var state = await _documents.GetOrCreateMutableAsync(factoryAsync);
            await Task.Delay(20);

            return state;
        }

        public Task<BackfillState> GetOrCreateImmutableAsync(Func<Task<BackfillState>> factoryAsync = null)
            => _documents.GetOrCreateImmutableAsync(factoryAsync);

        public Task UpdateAsync(BackfillState document, Func<BackfillState, Task> afterUpdateAsync = null)
            => _documents.UpdateAsync(document, afterUpdateAsync);
    }
}
