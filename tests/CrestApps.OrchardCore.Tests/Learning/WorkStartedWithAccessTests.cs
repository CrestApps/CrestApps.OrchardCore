using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning;

/// <summary>
/// Review 13 round 2, finding 2: a timed quiz attempt the learner started while they had access, and that the deadline
/// task submits after access ended, is still the learner's work and reaches the gradebook on the learner path. Work that
/// started after access ended, a result with no start, and a withdrawn or suspended enrollment are still refused.
/// </summary>
public sealed class WorkStartedWithAccessTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task R13F2_WorkStartedWhileTheLearnerHadAccess_IsRecordedAfterAccessEnded(bool expired)
    {
        // Arrange: access ended 30 minutes ago; the attempt started an hour ago. The upkeep may or may not have run.
        var (harness, enrollment) = await EnrollAsync(accessEndsUtc: LearningTestHarness.Now.AddMinutes(-30));
        await using var _ = harness;

        if (expired)
        {
            await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().ExpireEndedAsync());
        }

        // Act
        var update = await RecordAsync(harness, enrollment, LearningTestHarness.Now.AddHours(-1));
        var progress = await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().GetAsync(enrollment.ItemId));

        // Assert
        Assert.Null(update.RefusedReason);
        Assert.Equal(80, progress.Find("quiz").Score);
    }

    [Fact]
    public async Task R13F2_WorkStartedAfterAccessEnded_IsRefused()
    {
        // Arrange
        var (harness, enrollment) = await EnrollAsync(accessEndsUtc: LearningTestHarness.Now.AddMinutes(-30));
        await using var _ = harness;

        // Act
        var late = await RecordAsync(harness, enrollment, LearningTestHarness.Now.AddMinutes(-10));
        var unknown = await RecordAsync(harness, enrollment, workStartedUtc: null);

        // Assert
        Assert.Equal(LearningRefusals.NoAccess, late.RefusedReason);
        Assert.Equal(LearningRefusals.NoAccess, unknown.RefusedReason);
    }

    [Theory]
    [InlineData(EnrollmentStatus.Withdrawn)]
    [InlineData(EnrollmentStatus.Suspended)]
    public async Task R13F2_AWithdrawnOrSuspendedEnrollment_RefusesWorkStartedWithAccess(EnrollmentStatus status)
    {
        // Arrange
        var (harness, enrollment) = await EnrollAsync(accessEndsUtc: LearningTestHarness.Now.AddMinutes(-30));
        await using var _ = harness;
        await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().ChangeStatusAsync(enrollment.ItemId, status, "admin", "Test"));

        // Act
        var update = await RecordAsync(harness, enrollment, LearningTestHarness.Now.AddHours(-1));

        // Assert
        Assert.Equal(LearningRefusals.NoAccess, update.RefusedReason);
    }

    [Fact]
    public async Task R13F2_ALearnerSuspendedAfterTheWorkStarted_IsRefusedOnceTheEnrollmentExpired()
    {
        // Arrange: the attempt started an hour ago, staff suspended the learner since, and the upkeep then expired the
        // suspended enrollment because its access ended.
        var (harness, enrollment) = await EnrollAsync(accessEndsUtc: LearningTestHarness.Now.AddMinutes(-30));
        await using var _ = harness;
        await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().ChangeStatusAsync(enrollment.ItemId, EnrollmentStatus.Suspended, "admin", "Test"));
        await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().ExpireEndedAsync());
        var expired = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollment.ItemId));

        // Act
        var update = await RecordAsync(harness, enrollment, LearningTestHarness.Now.AddHours(-1));

        // Assert
        Assert.Equal(EnrollmentStatus.Expired, expired.Status);
        Assert.Equal(LearningRefusals.NoAccess, update.RefusedReason);
    }

    private static Task<ProgressUpdate> RecordAsync(CalendarTestHarness harness, Enrollment enrollment, DateTime? workStartedUtc)
        => harness.RunAsync(async services =>
        {
            var fresh = await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollment.ItemId);

            return await services.GetRequiredService<ILearnerProgressService>().RecordResultAsync(fresh, new CourseItemResult
            {
                ItemId = "quiz",
                Score = 80,
                Graded = true,
                Submitted = true,
                WorkStartedUtc = workStartedUtc,
            });
        });

    private static async Task<(CalendarTestHarness Harness, Enrollment Enrollment)> EnrollAsync(DateTime accessEndsUtc)
    {
        var (harness, courses, _) = await LearningTestHarness.CreateAsync();

        courses.AddCourse("c1");
        courses.AddItem("c1", "lesson");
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
