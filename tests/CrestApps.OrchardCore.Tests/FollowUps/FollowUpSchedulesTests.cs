using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// When follow-up steps are due and when the send window lets them go: whole days on the site's calendar across a
/// daylight saving change, and a window of local times that may wrap midnight.
/// </summary>
public sealed class FollowUpSchedulesTests
{
    private const string LosAngeles = "America/Los_Angeles";

    [Fact]
    public void BuildSteps_NumbersTheStepsInTheOrderTheyAreDue()
    {
        // Arrange
        var anchor = new DateTime(2026, 1, 5, 17, 0, 0, DateTimeKind.Utc);

        // Act
        var steps = FollowUpSchedules.BuildSteps(anchor, [TimeSpan.FromDays(10), TimeSpan.FromDays(2), TimeSpan.FromDays(5)], LosAngeles);

        // Assert
        Assert.Equal([1, 2, 3], steps.Select(step => step.Number));
        Assert.Equal([anchor.AddDays(2), anchor.AddDays(5), anchor.AddDays(10)], steps.Select(step => step.DueUtc));
        Assert.All(steps, step => Assert.Equal(FollowUpStepStatus.Scheduled, step.Status));
    }

    [Fact]
    public void BuildStepsBefore_CountsBackFromTheAnchor_TheEarliestFirst()
    {
        // Arrange
        var anchor = new DateTime(2026, 1, 20, 17, 0, 0, DateTimeKind.Utc);

        // Act
        var steps = FollowUpSchedules.BuildStepsBefore(anchor, [TimeSpan.FromDays(1), TimeSpan.FromDays(7), TimeSpan.FromHours(4)], LosAngeles, anchor.AddDays(-10));

        // Assert
        Assert.Equal([1, 2, 3], steps.Select(step => step.Number));
        Assert.Equal([anchor.AddDays(-7), anchor.AddDays(-1), anchor.AddHours(-4)], steps.Select(step => step.DueUtc));
        Assert.Equal([TimeSpan.FromDays(-7), TimeSpan.FromDays(-1), TimeSpan.FromHours(-4)], steps.Select(step => step.Offset));
    }

    [Fact]
    public void BuildStepsBefore_LeavesOutWhatWasAlreadyDue()
    {
        // Arrange: three days are left of a trial.
        var anchor = new DateTime(2026, 1, 20, 17, 0, 0, DateTimeKind.Utc);

        // Act
        var steps = FollowUpSchedules.BuildStepsBefore(anchor, [TimeSpan.FromDays(7), TimeSpan.FromDays(3), TimeSpan.FromDays(1)], LosAngeles, anchor.AddDays(-3));

        // Assert
        Assert.Equal((1, anchor.AddDays(-1)), (Assert.Single(steps).Number, steps[0].DueUtc));
    }

    [Fact]
    public void BuildStepsBefore_KeepsTheLocalTimeOfDay_AcrossTheSpringDaylightSavingChange()
    {
        // Arrange: Monday 9 March 2026, 10:00 PDT. Clocks moved forward on Sunday 8 March.
        var anchor = new DateTime(2026, 3, 9, 17, 0, 0, DateTimeKind.Utc);

        // Act
        var steps = FollowUpSchedules.BuildStepsBefore(anchor, [TimeSpan.FromDays(2)], LosAngeles, anchor.AddDays(-10));

        // Assert: Saturday 7 March, 10:00 PST, which is 18:00 UTC.
        Assert.Equal(new DateTime(2026, 3, 7, 18, 0, 0, DateTimeKind.Utc), Assert.Single(steps).DueUtc);
    }

    [Fact]
    public void DueUtc_KeepsTheLocalTimeOfDay_AcrossTheSpringDaylightSavingChange()
    {
        // Arrange: Saturday 7 March 2026, 10:00 PST. Clocks move forward on Sunday 8 March.
        var anchor = new DateTime(2026, 3, 7, 18, 0, 0, DateTimeKind.Utc);

        // Act
        var due = FollowUpSchedules.DueUtc(anchor, TimeSpan.FromDays(2), LosAngeles);

        // Assert: Monday 9 March, 10:00 PDT, which is 17:00 UTC.
        Assert.Equal(new DateTime(2026, 3, 9, 17, 0, 0, DateTimeKind.Utc), due);
        Assert.Equal(DateTimeKind.Utc, due.Kind);
    }

    [Fact]
    public void DueUtc_KeepsTheLocalTimeOfDay_AcrossTheFallDaylightSavingChange()
    {
        // Arrange: Saturday 31 October 2026, 10:00 PDT. Clocks move back on Sunday 1 November.
        var anchor = new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc);

        // Act
        var due = FollowUpSchedules.DueUtc(anchor, TimeSpan.FromDays(1) + TimeSpan.FromHours(2), LosAngeles);

        // Assert: Sunday 1 November, 10:00 PST plus two elapsed hours, which is 20:00 UTC.
        Assert.Equal(new DateTime(2026, 11, 1, 20, 0, 0, DateTimeKind.Utc), due);
    }

    [Fact]
    public void DueUtc_CountsHoursAsElapsedTime()
    {
        // Arrange: Sunday 8 March 2026, 01:00 PST; at 02:00 the clocks jump to 03:00.
        var anchor = new DateTime(2026, 3, 8, 9, 0, 0, DateTimeKind.Utc);

        // Act
        var due = FollowUpSchedules.DueUtc(anchor, TimeSpan.FromHours(4), LosAngeles);

        // Assert
        Assert.Equal(anchor.AddHours(4), due);
    }

    [Fact]
    public void NextOpenUtc_IsNow_InsideTheWindow()
    {
        // Arrange: 15 January 2026, 10:00 PST.
        var now = new DateTime(2026, 1, 15, 18, 0, 0, DateTimeKind.Utc);

        // Act
        var opens = FollowUpSchedules.NextOpenUtc(now, Window(9, 17), LosAngeles);

        // Assert
        Assert.Equal(now, opens);
    }

    [Fact]
    public void NextOpenUtc_WaitsForTheNextMorning_AfterTheWindowCloses()
    {
        // Arrange: 15 January 2026, 18:00 PST.
        var now = new DateTime(2026, 1, 16, 2, 0, 0, DateTimeKind.Utc);

        // Act
        var opens = FollowUpSchedules.NextOpenUtc(now, Window(9, 17), LosAngeles);

        // Assert: 16 January, 09:00 PST.
        Assert.Equal(new DateTime(2026, 1, 16, 17, 0, 0, DateTimeKind.Utc), opens);
    }

    [Fact]
    public void NextOpenUtc_WaitsForTheWindowToOpenLaterToday()
    {
        // Arrange: 15 January 2026, 07:30 PST.
        var now = new DateTime(2026, 1, 15, 15, 30, 0, DateTimeKind.Utc);

        // Act
        var opens = FollowUpSchedules.NextOpenUtc(now, Window(9, 17), LosAngeles);

        // Assert
        Assert.Equal(new DateTime(2026, 1, 15, 17, 0, 0, DateTimeKind.Utc), opens);
    }

    [Fact]
    public void NextOpenUtc_UsesTheSummerOffset_AfterTheDaylightSavingChange()
    {
        // Arrange: Saturday 7 March 2026, 18:00 PST; the window opens Sunday at 09:00 PDT.
        var now = new DateTime(2026, 3, 8, 2, 0, 0, DateTimeKind.Utc);

        // Act
        var opens = FollowUpSchedules.NextOpenUtc(now, Window(9, 17), LosAngeles);

        // Assert
        Assert.Equal(new DateTime(2026, 3, 8, 16, 0, 0, DateTimeKind.Utc), opens);
    }

    [Theory]
    [InlineData(23, true)]
    [InlineData(3, true)]
    [InlineData(12, false)]
    public void NextOpenUtc_HandlesAWindowThatWrapsMidnight(int localHour, bool open)
    {
        // Arrange: 15 January 2026 at the local hour, PST is UTC-8.
        var now = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc).AddHours(localHour + 8);

        // Act
        var opens = FollowUpSchedules.NextOpenUtc(now, Window(22, 6), LosAngeles);

        // Assert
        Assert.Equal(open ? now : new DateTime(2026, 1, 16, 6, 0, 0, DateTimeKind.Utc), opens);
    }

    [Fact]
    public void NextOpenUtc_IsAlwaysOpen_WithoutTimes()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 11, 0, 0, DateTimeKind.Utc);

        // Act and assert
        Assert.Equal(now, FollowUpSchedules.NextOpenUtc(now, null, LosAngeles));
        Assert.Equal(now, FollowUpSchedules.NextOpenUtc(now, new FollowUpSendWindow(), LosAngeles));
    }

    [Fact]
    public void NextOpenUtc_WaitsForTheSecondPass_WhenTheWindowStartsInTheRepeatedHour()
    {
        // Arrange: the clock goes back at 2:00 on 1 November 2026. It is 1:10 for the second time (PST, UTC-8), and the
        // window starts at 1:30, which was open before the clock went back.
        var window = new FollowUpSendWindow { From = new TimeSpan(1, 30, 0), To = TimeSpan.FromHours(17) };
        var now = new DateTime(2026, 11, 1, 9, 10, 0, DateTimeKind.Utc);

        // Act
        var opens = FollowUpSchedules.NextOpenUtc(now, window, LosAngeles);

        // Assert
        Assert.Equal(new DateTime(2026, 11, 1, 9, 30, 0, DateTimeKind.Utc), opens);
    }

    [Fact]
    public void NextOpenUtc_OpensInTheFirstPass_WhenItStillComes()
    {
        // Arrange: 1:10 for the first time (PDT, UTC-7).
        var window = new FollowUpSendWindow { From = new TimeSpan(1, 30, 0), To = TimeSpan.FromHours(17) };
        var now = new DateTime(2026, 11, 1, 8, 10, 0, DateTimeKind.Utc);

        // Act
        var opens = FollowUpSchedules.NextOpenUtc(now, window, LosAngeles);

        // Assert
        Assert.Equal(new DateTime(2026, 11, 1, 8, 30, 0, DateTimeKind.Utc), opens);
    }

    private static FollowUpSendWindow Window(int fromHour, int toHour)
        => new()
        {
            From = TimeSpan.FromHours(fromHour),
            To = TimeSpan.FromHours(toHour),
        };
}
