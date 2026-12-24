using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning;

public sealed class LearningUpkeepTests
{
    [Fact]
    public async Task RunAsync_ExpiresEndedAccess_RaisesAccessEndingOnce_AndInactiveLearnersOnce()
    {
        // Arrange
        var (harness, courses, observer) = await LearningTestHarness.CreateAsync();
        await using var _ = harness;
        courses.AddCourse("course1");
        courses.AddItem("course1", "lesson");
        var ended = await EnrollAsync(harness, "ended", LearningTestHarness.Now.AddHours(-1));
        var ending = await EnrollAsync(harness, "ending", LearningTestHarness.Now.AddDays(3));
        var later = await EnrollAsync(harness, "later", LearningTestHarness.Now.AddDays(30));
        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var enrollment = await store.FindByIdAsync(later.ItemId);

            enrollment.CreatedUtc = LearningTestHarness.Now.AddDays(-30);
            enrollment.LastActivityUtc = LearningTestHarness.Now.AddDays(-20);
            await store.SaveAsync(enrollment);
        });

        // Act
        await harness.RunAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());
        await harness.RunAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());

        // Assert
        Assert.Equal(EnrollmentStatus.Expired, (await FindAsync(harness, ended.ItemId)).Status);
        Assert.Single(observer.Events, name => name == "Status:Active->Expired");
        Assert.Single(observer.Events, name => name == "AccessEnding:" + ending.ItemId);
        Assert.Single(observer.Events, name => name == "Inactive:" + later.ItemId);
        Assert.DoesNotContain(observer.Events, name => name == "Inactive:" + ending.ItemId);
    }

    [Fact]
    public async Task RunAsync_RaisesDueSoonAndOverdueOnce_ForOpenEnrollmentsOnly()
    {
        // Arrange
        var (harness, courses, observer) = await LearningTestHarness.CreateAsync();
        await using var _ = harness;
        courses.AddCourse("course1");
        courses.AddItem("course1", "lesson");
        var soon = await EnrollAsync(harness, "soon", LearningTestHarness.Now.AddDays(60), LearningTestHarness.Now.AddDays(2));
        var late = await EnrollAsync(harness, "late", LearningTestHarness.Now.AddDays(60), LearningTestHarness.Now.AddDays(-1));
        var far = await EnrollAsync(harness, "far", LearningTestHarness.Now.AddDays(60), LearningTestHarness.Now.AddDays(20));

        // Act
        await harness.RunAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());
        await harness.RunAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());

        // Assert
        Assert.Single(observer.Events, name => name == "DueSoon:" + soon.ItemId);
        Assert.Single(observer.Events, name => name == "Overdue:" + late.ItemId);
        Assert.DoesNotContain(observer.Events, name => name.EndsWith(far.ItemId, StringComparison.Ordinal) && !name.StartsWith("Enrolled", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListExpiredAsync_ListsTheMostRecentlyExpiredFirst()
    {
        // Arrange: the upkeep reads a bounded number of pages of recently expired enrollments each run, so when there
        // are more than that, the ones that expired last (whose deadline submits are still to come) must come first.
        var (harness, courses, _) = await LearningTestHarness.CreateAsync();
        await using var _ = harness;
        courses.AddCourse("course1");
        courses.AddItem("course1", "lesson");
        await EnrollAsync(harness, "earlier", LearningTestHarness.Now.AddHours(-40));
        var latest = await EnrollAsync(harness, "latest", LearningTestHarness.Now.AddHours(-1));
        await EnrollAsync(harness, "middle", LearningTestHarness.Now.AddHours(-20));
        await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().ExpireEndedAsync());

        // Act
        var first = await harness.RunAsync(services => services.GetRequiredService<EnrollmentStore>().ListExpiredAsync(LearningTestHarness.Now.AddHours(-48), LearningTestHarness.Now, 0, 1));

        // Assert
        Assert.Equal(latest.ItemId, Assert.Single(first).ItemId);
    }

    private static async Task<Enrollment> EnrollAsync(CalendarTestHarness harness, string userId, DateTime accessEndsUtc, DateTime? dueUtc)
    {
        var result = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = userId,
            CourseId = "course1",
            Source = LearningConstants.EnrollmentSources.Manual,
            SourceId = "m-" + userId,
            AccessEndsUtc = accessEndsUtc,
            DueUtc = dueUtc,
        }));

        return result.Enrollment;
    }

    private static async Task<Enrollment> EnrollAsync(CalendarTestHarness harness, string userId, DateTime accessEndsUtc)
    {
        var result = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = userId,
            CourseId = "course1",
            Source = LearningConstants.EnrollmentSources.Manual,
            SourceId = "m-" + userId,
            AccessEndsUtc = accessEndsUtc,
        }));

        return result.Enrollment;
    }

    private static Task<Enrollment> FindAsync(CalendarTestHarness harness, string id)
        => harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(id), commit: false);
}
