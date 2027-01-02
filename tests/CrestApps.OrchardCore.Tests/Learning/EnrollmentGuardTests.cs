using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Learning;

/// <summary>
/// What happens when something outside the course, such as the plan of the site, lets nobody else in.
/// </summary>
public sealed class EnrollmentGuardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ANewEnrollment_IsRefused_ButWhoIsEnrolledGoesOn()
    {
        // Arrange
        var full = false;
        var (harness, courses, _) = await LearningTestHarness.CreateAsync(services => services.AddSingleton(Guard(() => full)));
        await using var _ = harness;
        courses.AddCourse("course1");
        await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(Request("ana"), Token));
        full = true;

        // Act
        var another = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(Request("ben"), Token));
        var again = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(Request("ana", "other"), Token));

        // Assert
        Assert.Equal(EnrollmentErrors.Refused, another.ErrorCode);
        Assert.Equal("For staff", another.Refusal.StaffMessage);
        Assert.Null(another.Enrollment);
        Assert.True(again.Succeeded, again.ErrorCode);
    }

    [Fact]
    public async Task WhoPaid_IsLetIn_AndTheHistoryTellsWhatWasRefused()
    {
        // Arrange
        var (harness, courses, _) = await LearningTestHarness.CreateAsync(services => services.AddSingleton(Guard(() => true)));
        await using var _ = harness;
        courses.AddCourse("course1");
        var request = Request("ana");
        request.WasAcceptedBefore = true;

        // Act
        var result = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(request, Token));

        // Assert
        Assert.True(result.Succeeded, result.ErrorCode);
        Assert.Equal(EnrollmentStatus.Active, result.Enrollment.Status);
        var change = Assert.Single(result.Enrollment.History);
        Assert.Equal(EnrollmentStatus.Active, change.To);
        Assert.Equal("For staff", change.Reason);
    }

    [Fact]
    public async Task ActiveLearners_CountOnceEach_FromTheMomentGiven()
    {
        // Arrange: Ana learns in two courses, Ben learned before, Cid only enrolled.
        var (harness, courses, _) = await LearningTestHarness.CreateAsync(services => services.AddScoped<ActiveLearnerCounter>());
        await using var _ = harness;
        var since = LearningTestHarness.Now.AddDays(-5);

        foreach (var (user, course, activity) in new (string, string, DateTime?)[] { ("ana", "course1", since), ("ana", "course2", since.AddDays(2)), ("ben", "course1", since.AddSeconds(-1)), ("cid", "course1", null) })
        {
            courses.AddCourse(course);
            await harness.RunAsync(async services =>
            {
                var created = await services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest { UserId = user, CourseId = course, Source = "Test", SourceId = user }, Token);
                var store = services.GetRequiredService<EnrollmentStore>();
                var enrollment = await store.FindFreshAsync(created.Enrollment.ItemId, Token);
                enrollment.LastActivityUtc = activity;
                await store.SaveAsync(enrollment, Token);

                return true;
            });
        }

        // Act
        var count = await harness.RunAsync(services => services.GetRequiredService<ActiveLearnerCounter>().CountSinceAsync(since, Token));
        var ana = await harness.RunAsync(services => services.GetRequiredService<ActiveLearnerCounter>().WasActiveSinceAsync("ana", since, Token));
        var ben = await harness.RunAsync(services => services.GetRequiredService<ActiveLearnerCounter>().WasActiveSinceAsync("ben", since, Token));

        // Assert
        Assert.Equal(1, count);
        Assert.True(ana);
        Assert.False(ben);
    }

    private static EnrollmentRequest Request(string userId, string sourceId = "by-hand")
        => new() { UserId = userId, CourseId = "course1", Source = LearningConstants.EnrollmentSources.Manual, SourceId = sourceId };

    private static IEnrollmentGuard Guard(Func<bool> isFull)
    {
        var guard = new Mock<IEnrollmentGuard>();
        guard.Setup(value => value.CheckAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => isFull() ? new EnrollmentRefusal(new LocalizedString("Learner", "For learners"), new LocalizedString("Staff", "For staff")) : null);

        return guard.Object;
    }
}
