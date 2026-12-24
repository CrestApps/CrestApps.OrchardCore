using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Pins how Commerce › Inventory commits a stock change, moved into <see cref="StockChanges.CommitAsync"/>: a change that
/// failed is not committed, a change is committed once, and a change another one beat to the same stock is dropped and
/// reported as busy.
/// </summary>
public sealed class StockChangesTests
{
    /// <summary>
    /// A change that succeeded is committed and returned as it was.
    /// </summary>
    [Fact]
    public async Task CommitAsync_Succeeded_CommitsTheChange()
    {
        // Arrange
        var session = new Mock<ISession>();
        var change = StockChangeResult.Success(new StockItem { ItemId = "item-1" });

        // Act
        var result = await StockChanges.CommitAsync(session.Object, change, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(change, result);
        session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        session.Verify(value => value.CancelAsync(), Times.Never);
    }

    /// <summary>
    /// A change that failed is returned without committing anything.
    /// </summary>
    [Fact]
    public async Task CommitAsync_Failed_CommitsNothing()
    {
        // Arrange
        var session = new Mock<ISession>();
        var change = StockChangeResult.Fail(StockChangeError.NotEnoughAtLocation);

        // Act
        var result = await StockChanges.CommitAsync(session.Object, change, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(change, result);
        session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// When another change to the same stock was committed first, the session's work is canceled and the change is
    /// reported as busy, so the page asks to try again.
    /// </summary>
    [Fact]
    public async Task CommitAsync_Concurrency_CancelsAndReportsBusy()
    {
        // Arrange
        var session = new Mock<ISession>();
        session
            .Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException(new Document()));

        // Act
        var result = await StockChanges.CommitAsync(session.Object, StockChangeResult.Success(new StockItem { ItemId = "item-1" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(StockChangeError.Busy, result.Error);
        session.Verify(value => value.CancelAsync(), Times.Once);
    }
}
