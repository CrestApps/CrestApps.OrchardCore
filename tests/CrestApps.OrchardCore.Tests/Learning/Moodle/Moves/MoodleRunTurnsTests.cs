using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The turns the sites of one server take to move.
/// </summary>
public sealed class MoodleRunTurnsTests
{
    private static readonly DateTime _now = new(2027, 1, 4, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void TryTake_MoreSitesThanPlaces_LetsTheFirstOnesMove()
    {
        // Arrange
        var turns = new MoodleRunTurns();

        // Act
        var first = turns.TryTake("a", 2, _now);
        var second = turns.TryTake("b", 2, _now);
        var third = turns.TryTake("c", 2, _now);

        // Assert
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Null(third);
    }

    [Fact]
    public void TryTake_WhenATurnEnds_TheSiteThatWaitedLongestIsNext()
    {
        // Arrange: a has the only place, then b asks, then c.
        var turns = new MoodleRunTurns();
        var turn = turns.TryTake("a", 1, _now);
        Assert.Null(turns.TryTake("b", 1, _now));
        Assert.Null(turns.TryTake("c", 1, _now));
        turn.Dispose();

        // Act: a wants to go on, and c asks before b.
        var again = turns.TryTake("a", 1, _now.AddMinutes(5));
        var c = turns.TryTake("c", 1, _now.AddMinutes(5));
        var b = turns.TryTake("b", 1, _now.AddMinutes(5));

        // Assert
        Assert.Null(again);
        Assert.Null(c);
        Assert.NotNull(b);
    }

    [Fact]
    public void TryTake_AfterASiteStoppedAsking_GivesItsPlaceToTheNext()
    {
        // Arrange: b was paused while it waited.
        var turns = new MoodleRunTurns();
        var turn = turns.TryTake("a", 1, _now);
        Assert.Null(turns.TryTake("b", 1, _now));
        turn.Dispose();

        // Act
        var soon = turns.TryTake("a", 1, _now.AddMinutes(5));
        var later = turns.TryTake("a", 1, _now.AddMinutes(20));

        // Assert
        Assert.Null(soon);
        Assert.NotNull(later);
    }

    [Fact]
    public void TryTake_BySiteThatMovesAlready_IsRefused()
    {
        // Arrange
        var turns = new MoodleRunTurns();
        var turn = turns.TryTake("a", 2, _now);

        // Act
        var second = turns.TryTake("A", 2, _now);
        turn.Dispose();
        turn.Dispose();
        var next = turns.TryTake("a", 2, _now);

        // Assert
        Assert.Null(second);
        Assert.NotNull(next);
    }
}
