using CrestApps.Core.Security;
using CrestApps.OrchardCore.Learning.Cohorts;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Learning;

/// <summary>
/// The cohorts of a course enroll all their members, so the person who saves them is recorded on the course, and they are
/// applied only when that person may manage enrollments (see the integration tests of cohorts). A chat that goes on after
/// its browser disconnects has no request, and the posted name was kept: whoever the caller chose, or no one, which counts
/// as the site itself.
/// </summary>
public sealed class LearningCohortsContentHandlerTests
{
    [Theory]
    [InlineData(true, null, "editor")]
    [InlineData(true, "admin", "editor")]
    [InlineData(false, "admin", "admin")]
    [InlineData(false, null, null)]
    public async Task TheCallerOfAChatWithoutItsRequest_IsWhoLinkedTheCohorts_AndABackgroundTaskKeepsWhoDid(bool fromChat, string posted, string expected)
    {
        // Arrange
        var handler = new LearningCohortsContentHandler(
            Mock.Of<IHttpContextAccessor>(),
            fromChat ? [Mock.Of<IUserAccessor>(accessor => accessor.User == CalendarTestHarness.User("editor"))] : []);
        var course = new ContentItem { ContentItemId = "course1" };
        course.Alter<LearningCohortsPart>(part =>
        {
            part.CohortIds = ["cohort1"];
            part.LinkedBy = posted;
        });

        // Act
        await handler.UpdatingAsync(new UpdateContentContext(course));

        // Assert
        Assert.Equal(expected, course.GetOrCreate<LearningCohortsPart>().LinkedBy);
    }
}
