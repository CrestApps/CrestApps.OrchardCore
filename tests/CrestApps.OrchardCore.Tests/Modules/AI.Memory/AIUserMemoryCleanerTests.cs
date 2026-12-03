using CrestApps.Core.AI.Memory;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Memory;

/// <summary>
/// Pins what the user memory page's Clear action moved into <see cref="AIUserMemoryCleaner"/>: only the user's own memories
/// are deleted, each through the manager, and the result tells how many were found and how many were removed.
/// </summary>
public sealed class AIUserMemoryCleanerTests
{
    /// <summary>
    /// A user without memories reads nothing more and deletes nothing.
    /// </summary>
    [Fact]
    public async Task ClearAsync_NoMemories_DeletesNothing()
    {
        // Arrange
        var store = new Mock<IAIMemoryStore>();
        store.Setup(value => value.CountByUserAsync("user-1")).ReturnsAsync(0);
        var manager = new Mock<ICatalogManager<AIMemoryEntry>>();

        // Act
        var result = await AIUserMemoryCleaner.ClearAsync(store.Object, manager.Object, "user-1");

        // Assert
        Assert.Equal(new AIUserMemoryClearResult(0, 0), result);
        store.Verify(value => value.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        manager.Verify(value => value.DeleteAsync(It.IsAny<AIMemoryEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Only the user's memories are deleted, matched exactly by user ID, and all of them are counted as removed.
    /// </summary>
    [Fact]
    public async Task ClearAsync_DeletesOnlyTheUsersMemories()
    {
        // Arrange
        var deleted = new List<string>();
        var store = Store(
            new AIMemoryEntry { ItemId = "memory-1", UserId = "user-1" },
            new AIMemoryEntry { ItemId = "memory-2", UserId = "USER-1" },
            new AIMemoryEntry { ItemId = "memory-3", UserId = "user-2" },
            new AIMemoryEntry { ItemId = "memory-4", UserId = "user-1" });
        var manager = Manager(memory => { deleted.Add(memory.ItemId); return true; });

        // Act
        var result = await AIUserMemoryCleaner.ClearAsync(store.Object, manager.Object, "user-1");

        // Assert
        Assert.Equal(new AIUserMemoryClearResult(2, 2), result);
        Assert.Equal(["memory-1", "memory-4"], deleted);
    }

    /// <summary>
    /// A memory the manager does not delete is counted as found but not removed, so the page can warn that only some
    /// were cleared, or none.
    /// </summary>
    [Fact]
    public async Task ClearAsync_FailedDeletes_AreNotCountedAsRemoved()
    {
        // Arrange
        var store = Store(
            new AIMemoryEntry { ItemId = "memory-1", UserId = "user-1" },
            new AIMemoryEntry { ItemId = "memory-2", UserId = "user-1" },
            new AIMemoryEntry { ItemId = "memory-3", UserId = "user-1" });
        var some = Manager(memory => memory.ItemId != "memory-2");
        var none = Manager(_ => false);

        // Act
        var partly = await AIUserMemoryCleaner.ClearAsync(store.Object, some.Object, "user-1");
        var failed = await AIUserMemoryCleaner.ClearAsync(store.Object, none.Object, "user-1");

        // Assert
        Assert.Equal(new AIUserMemoryClearResult(3, 2), partly);
        Assert.Equal(new AIUserMemoryClearResult(3, 0), failed);
        some.Verify(value => value.DeleteAsync(It.IsAny<AIMemoryEntry>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    /// <summary>
    /// When the count says there are memories but none of the stored ones is the user's, nothing is found or deleted.
    /// </summary>
    [Fact]
    public async Task ClearAsync_CountedButNoneStored_FindsNothing()
    {
        // Arrange
        var store = Store(new AIMemoryEntry { ItemId = "memory-3", UserId = "user-2" });
        store.Setup(value => value.CountByUserAsync("user-1")).ReturnsAsync(2);
        var manager = new Mock<ICatalogManager<AIMemoryEntry>>();

        // Act
        var result = await AIUserMemoryCleaner.ClearAsync(store.Object, manager.Object, "user-1");

        // Assert
        Assert.Equal(new AIUserMemoryClearResult(0, 0), result);
        manager.Verify(value => value.DeleteAsync(It.IsAny<AIMemoryEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Mock<IAIMemoryStore> Store(params AIMemoryEntry[] memories)
    {
        var store = new Mock<IAIMemoryStore>();
        store
            .Setup(value => value.CountByUserAsync(It.IsAny<string>()))
            .ReturnsAsync((string userId) => memories.Count(memory => memory.UserId == userId));
        store
            .Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(memories);

        return store;
    }

    private static Mock<ICatalogManager<AIMemoryEntry>> Manager(Func<AIMemoryEntry, bool> delete)
    {
        var manager = new Mock<ICatalogManager<AIMemoryEntry>>();
        manager
            .Setup(value => value.DeleteAsync(It.IsAny<AIMemoryEntry>(), It.IsAny<CancellationToken>()))
            .Returns((AIMemoryEntry memory, CancellationToken _) => ValueTask.FromResult(delete(memory)));

        return manager;
    }
}
