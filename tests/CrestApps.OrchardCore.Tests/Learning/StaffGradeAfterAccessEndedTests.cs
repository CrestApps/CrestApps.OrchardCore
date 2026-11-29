using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning;

/// <summary>
/// Review 13 R2: the hourly upkeep moves an enrollment whose access ended to Expired. A grade the course staff give
/// afterwards (an essay handed in on the last day and graded a week later) still reaches the gradebook; a withdrawn or a
/// suspended enrollment still refuses it.
/// </summary>
public sealed class StaffGradeAfterAccessEndedTests
{
    [Fact]
    public async Task R2_AStaffGrade_OnAnExpiredEnrollment_IsRecorded()
    {
        // Arrange
        var (harness, enrollment) = await EnrollAsync(EnrollmentStatus.Expired, reason: null);
        await using var _ = harness;

        // Act
        var update = await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>()
            .RecordStaffResultAsync(enrollment, new CourseItemResult { ItemId = "essay", Score = 90, Graded = true, Submitted = true }, "grader1"));
        var progress = await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().GetAsync(enrollment.ItemId));
        var after = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollment.ItemId));

        // Assert: the grade is recorded; the enrollment stays expired, since an expired enrollment can't complete.
        Assert.Null(update.RefusedReason);
        Assert.Equal(90, progress.Find("essay").Score);
        Assert.Equal(EnrollmentStatus.Expired, after.Status);
    }

    [Theory]
    [InlineData(EnrollmentStatus.Withdrawn)]
    [InlineData(EnrollmentStatus.Suspended)]
    public async Task R2_AStaffGrade_OnAWithdrawnOrSuspendedEnrollment_IsRefused(EnrollmentStatus status)
    {
        // Arrange
        var (harness, enrollment) = await EnrollAsync(status, reason: "Test");
        await using var _ = harness;

        // Act
        var update = await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>()
            .RecordStaffResultAsync(enrollment, new CourseItemResult { ItemId = "essay", Score = 90, Graded = true, Submitted = true }, "grader1"));

        // Assert
        Assert.Equal(LearningRefusals.NoAccess, update.RefusedReason);
    }

    private static async Task<(CalendarTestHarness Harness, Enrollment Enrollment)> EnrollAsync(EnrollmentStatus status, string reason)
    {
        var (harness, courses, _) = await LearningTestHarness.CreateAsync();

        courses.AddCourse("c1");
        courses.AddItem("c1", "lesson");
        courses.AddItem("c1", "essay", completionMode: CompletionModes.Graded, configure: part => part.Gradable = true);

        var enrolled = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest { UserId = "ana", CourseId = "c1", Source = "Test", SourceId = "ana", Actor = "admin" }));
        var moved = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().ChangeStatusAsync(enrolled.Enrollment.ItemId, status, "admin", reason));

        Assert.True(moved.Succeeded);

        return (harness, moved.Enrollment);
    }
}
