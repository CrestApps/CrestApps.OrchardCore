using CrestApps.OrchardCore.FollowUps;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// The schedule text of a kind of follow-up: days by default, hours and minutes with a unit, in order without repeats.
/// </summary>
public sealed class FollowUpOffsetsTests
{
    [Fact]
    public void TryParse_ReadsDaysByDefault_InOrder_WithoutRepeats()
    {
        // Act
        var parsed = FollowUpOffsets.TryParse("10, 2; 5, 2", out var offsets);

        // Assert
        Assert.True(parsed);
        Assert.Equal([TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(10)], offsets);
    }

    [Fact]
    public void TryParse_ReadsHoursAndMinutes()
    {
        // Act
        var parsed = FollowUpOffsets.TryParse("1d, 4h, 30m", out var offsets);

        // Assert
        Assert.True(parsed);
        Assert.Equal([TimeSpan.FromMinutes(30), TimeSpan.FromHours(4), TimeSpan.FromDays(1)], offsets);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void TryParse_ReadsAnEmptyTextAsAnEmptySchedule(string text)
    {
        // Act
        var parsed = FollowUpOffsets.TryParse(text, out var offsets);

        // Assert
        Assert.True(parsed);
        Assert.Empty(offsets);
    }

    [Theory]
    [InlineData("two days")]
    [InlineData("2, x")]
    [InlineData("-1")]
    [InlineData("367")]
    [InlineData("8785h")]
    [InlineData("527041m")]
    [InlineData("2147483647")]
    [InlineData("2147483647d")]
    [InlineData("2147483647h")]
    [InlineData("2147483647m")]
    [InlineData("99999999999999999999")]
    [InlineData("2w")]
    public void TryParse_RefusesWhatIsNotAnOffsetOfUpToAYear(string text)
    {
        // Act
        var parsed = FollowUpOffsets.TryParse(text, out var offsets);

        // Assert
        Assert.False(parsed);
        Assert.Empty(offsets);
    }

    [Theory]
    [InlineData("366")]
    [InlineData("8784h")]
    [InlineData("527040m")]
    public void TryParse_ReadsTheLongestOffset_InEveryUnit(string text)
    {
        // Act
        var parsed = FollowUpOffsets.TryParse(text, out var offsets);

        // Assert
        Assert.True(parsed);
        Assert.Equal([FollowUpOffsets.MaxOffset], offsets);
    }

    [Fact]
    public void TryParse_RefusesMoreThanTheMostSteps()
    {
        // Arrange
        var text = string.Join(", ", Enumerable.Range(1, FollowUpOffsets.MaxSteps + 1));

        // Act
        var parsed = FollowUpOffsets.TryParse(text, out _);

        // Assert
        Assert.False(parsed);
    }

    [Fact]
    public void Format_WritesWhatTryParseReads()
    {
        // Arrange
        TimeSpan[] offsets = [TimeSpan.FromDays(10), TimeSpan.FromHours(4), TimeSpan.FromDays(2), TimeSpan.FromMinutes(90)];

        // Act
        var text = FollowUpOffsets.Format(offsets);

        // Assert
        Assert.Equal("90m, 4h, 2, 10", text);
        Assert.True(FollowUpOffsets.TryParse(text, out var parsed));
        Assert.Equal(offsets.Order(), parsed);
    }
}
