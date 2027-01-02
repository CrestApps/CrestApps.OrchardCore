using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Records;

/// <summary>
/// One answer to "which record here is this outside record", whoever knows it.
/// </summary>
public sealed class ExternalRecordLookupTests
{
    private static readonly ExternalRecordKey _first = new("Moodle/a", "user", "1");
    private static readonly ExternalRecordKey _second = new("Moodle/a", "user", "2");

    [Fact]
    public async Task Find_TheLowestOrderWins_AndTheNextIsAskedOnlyForTheRest()
    {
        // Arrange
        var decided = Source(-10, (_first, new RecordRef("User", "decided")));
        var imported = Source(0, (_first, new RecordRef("User", "imported")), (_second, new RecordRef("User", "u2")));
        var lookup = new ExternalRecordLookup([imported.Object, decided.Object]);

        // Act
        var found = await lookup.FindAsync([_first, _second, _first, default], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("decided", found[_first].Id);
        Assert.Equal("u2", found[_second].Id);
        imported.Verify(source => source.FindAsync(It.Is<IReadOnlyCollection<ExternalRecordKey>>(keys => keys.Single() == _second), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Find_WhenEveryRecordIsKnown_AsksNoFurtherSource()
    {
        // Arrange
        var first = Source(0, (_first, new RecordRef("User", "u1")));
        var second = Source(1);
        var lookup = new ExternalRecordLookup([first.Object, second.Object]);

        // Act
        await lookup.FindAsync([_first], TestContext.Current.CancellationToken);

        // Assert
        second.Verify(source => source.FindAsync(It.IsAny<IReadOnlyCollection<ExternalRecordKey>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Find_WithoutASource_FindsNothing()
    {
        // Arrange
        await using var services = new ServiceCollection().AddExternalRecordLookup().AddExternalRecordLookup().BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();

        // Act
        var found = await scope.ServiceProvider.GetServices<IExternalRecordLookup>().Single().FindAsync([_first], TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(found);
    }

    private static Mock<IExternalRecordSource> Source(int order, params (ExternalRecordKey Key, RecordRef Record)[] known)
    {
        var source = new Mock<IExternalRecordSource>();

        source.SetupGet(s => s.Order).Returns(order);
        source
            .Setup(s => s.FindAsync(It.IsAny<IReadOnlyCollection<ExternalRecordKey>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<ExternalRecordKey> keys, CancellationToken _) => known.Where(pair => keys.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Record));

        return source;
    }
}
