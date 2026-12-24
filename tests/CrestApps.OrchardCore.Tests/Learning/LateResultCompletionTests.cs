using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning;

/// <summary>
/// Review 13 round 3, N2: a result recorded after the learner's access ended (a timed attempt submitted at its deadline,
/// or a late staff grade) is kept on the item but never completes the course, whether or not the hourly upkeep has
/// expired the enrollment yet. Before, an enrollment still Active past its end completed and an Expired one didn't, so
/// the outcome depended on when the upkeep last ran.
/// </summary>
public sealed class LateResultCompletionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task N2_ATimedAttemptSubmittedAfterAccessEnded_IsRecordedButDoesNotCompleteTheCourse(bool expired)
    {
        // Arrange: access ended 30 minutes ago and the attempt started an hour ago. The upkeep may or may not have run.
        var (harness, enrollment) = await EnrollAsync(LearningTestHarness.Now.AddMinutes(-30));
        await using var _ = harness;

        if (expired)
        {
            await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().ExpireEndedAsync());
        }

        // Act
        var update = await harness.RunAsync(async services =>
        {
            var fresh = await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollment.ItemId);

            return await services.GetRequiredService<ILearnerProgressService>().RecordResultAsync(fresh, Result(workStartedUtc: LearningTestHarness.Now.AddHours(-1)));
        });
        var after = await FindAsync(harness, enrollment);
        var progress = await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().GetAsync(enrollment.ItemId));

        // Assert: the attempt reaches the gradebook, and the course stays open either way.
        Assert.Null(update.RefusedReason);
        Assert.Equal(80, progress.Find("quiz").Score);
        Assert.Equal(expired ? EnrollmentStatus.Expired : EnrollmentStatus.Active, after.Status);
    }

    [Fact]
    public async Task N2_AStaffGradeAfterAccessEnded_OnAnEnrollmentNotExpiredYet_DoesNotCompleteTheCourse()
    {
        // Arrange: access ended, but the upkeep hasn't run, so the enrollment is still Active.
        var (harness, enrollment) = await EnrollAsync(LearningTestHarness.Now.AddMinutes(-30));
        await using var _ = harness;

        // Act
        var update = await harness.RunAsync(async services =>
        {
            var fresh = await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollment.ItemId);

            return await services.GetRequiredService<ILearnerProgressService>().RecordStaffResultAsync(fresh, Result(workStartedUtc: null), "grader1");
        });
        var after = await FindAsync(harness, enrollment);

        // Assert
        Assert.Null(update.RefusedReason);
        Assert.Equal(EnrollmentStatus.Active, after.Status);
    }

    [Fact]
    public async Task N2_AResultWhileTheLearnerHasAccess_StillCompletesTheCourse()
    {
        // Arrange
        var (harness, enrollment) = await EnrollAsync(LearningTestHarness.Now.AddDays(1));
        await using var _ = harness;

        // Act
        var update = await harness.RunAsync(async services =>
        {
            var fresh = await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollment.ItemId);

            return await services.GetRequiredService<ILearnerProgressService>().RecordResultAsync(fresh, Result(workStartedUtc: LearningTestHarness.Now.AddHours(-1)));
        });
        var after = await FindAsync(harness, enrollment);

        // Assert
        Assert.Null(update.RefusedReason);
        Assert.Equal(EnrollmentStatus.Completed, after.Status);
    }

    private static CourseItemResult Result(DateTime? workStartedUtc)
        => new()
        {
            ItemId = "quiz",
            Score = 80,
            Graded = true,
            Submitted = true,
            WorkStartedUtc = workStartedUtc,
        };

    private static Task<Enrollment> FindAsync(CalendarTestHarness harness, Enrollment enrollment)
        => harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollment.ItemId));

    // A course with one graded quiz, so recording the quiz is all the course needs to complete.
    private static async Task<(CalendarTestHarness Harness, Enrollment Enrollment)> EnrollAsync(DateTime accessEndsUtc)
    {
        var (harness, courses, _) = await LearningTestHarness.CreateAsync();

        courses.AddCourse("c1");
        courses.AddItem("c1", "quiz", completionMode: CompletionModes.Graded, configure: part => part.Gradable = true);

        var enrolled = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = "ana",
            CourseId = "c1",
            Source = "Test",
            SourceId = "ana",
            Actor = "admin",
            AccessEndsUtc = accessEndsUtc,
        }));

        Assert.True(enrolled.Succeeded, enrolled.ErrorCode);

        return (harness, enrolled.Enrollment);
    }
}
