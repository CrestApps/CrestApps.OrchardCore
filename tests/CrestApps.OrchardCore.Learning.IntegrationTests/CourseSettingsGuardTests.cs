using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Title.Models;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The staff and the enrollment mode of a course change only for a course manager or an instructor of the published
/// course, whatever saves the course: the editor, the content API (which loads, updates and publishes through the
/// content manager, as these tests do; the API itself needs a bearer token the test site does not issue) or an import.
/// </summary>
[Collection(LearningSiteCollection.Name)]
public sealed class CourseSettingsGuardTests
{
    private readonly LearningSiteFixture _fixture;

    public CourseSettingsGuardTests(LearningSiteFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ASignedInPersonWhoMayNotChangeCourseSettings_CannotSaveStaffOrTheEnrollmentMode()
    {
        // Act: learner2 saves the course with themselves as an instructor and enrollment closed, then imports the same.
        await AsUserAsync("learner2", async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = await contentManager.GetAsync(_fixture.CourseId, VersionOptions.DraftRequired);

            course.Alter<CoursePart>(part =>
            {
                part.Staff = [.. part.Staff, new CourseStaffMember { UserId = _fixture.SpareLearnerId, Role = LearningConstants.CourseStaffRoles.Instructor }];
                part.EnrollmentMode = EnrollmentMode.Closed;
            });

            await contentManager.UpdateAsync(course);
            await contentManager.PublishAsync(course);
        });

        string importedVersionId = null;

        await AsUserAsync("learner2", async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            // A copy that is not stored, as an import file brings it: CloneAsync stores a new item, and giving that stored
            // clone the course's id left the shared course with two latest versions (review round 9, the Deep Linking
            // test that failed only after this one).
            var published = await contentManager.GetAsync(_fixture.CourseId, VersionOptions.Published);
            var imported = System.Text.Json.JsonSerializer.Deserialize<ContentItem>(System.Text.Json.JsonSerializer.Serialize(published));

            imported.Id = 0;
            imported.ContentItemVersionId = importedVersionId = global::OrchardCore.IdGenerator.GenerateId();
            imported.Alter<CoursePart>(part =>
            {
                part.Staff = [new CourseStaffMember { UserId = _fixture.SpareLearnerId, Role = LearningConstants.CourseStaffRoles.Instructor }];
                part.EnrollmentMode = EnrollmentMode.Closed;
            });

            await contentManager.ImportAsync([imported]);
        });

        // Assert
        var stored = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<IContentManager>().GetAsync(_fixture.CourseId, VersionOptions.Published)).Get<CoursePart>(nameof(CoursePart)));
        Assert.Equal(EnrollmentMode.Open, stored.EnrollmentMode);
        Assert.DoesNotContain(stored.Staff, member => member.UserId == _fixture.SpareLearnerId);
        Assert.Contains(stored.Staff, member => member.UserId == _fixture.InstructorId);

        // The import was stored (as the latest version), and the shared course is left with one latest version, so the
        // tests that read its draft after this one see it.
        var latest = await _fixture.InTenantAsync(async services => await services.GetRequiredService<global::YesSql.ISession>()
            .QueryIndex<global::OrchardCore.ContentManagement.Records.ContentItemIndex>(index => index.ContentItemId == _fixture.CourseId && index.Latest)
            .ListAsync());
        Assert.Equal(importedVersionId, Assert.Single(latest).ContentItemVersionId);
    }

    [Fact]
    public async Task ARestoreInAScopeOfItsOwn_StillHasItsCaller_AndIsStored()
    {
        // Arrange: a course that had another instructor, who was taken off it.
        string oldVersionId = null;
        var courseId = await SaveCourseAsync(null, "Before", _fixture.SpareLearnerId, versionId => oldVersionId = versionId);
        await SaveCourseAsync(courseId, "After", _fixture.InstructorId);

        // Act: as the assistant's restoreContentItemVersion does, so a refused restore can't cancel the chat's own session.
        await AsUserAsync("learner2", _ => ShellScope.UsingChildScopeAsync(async scope =>
        {
            var contentManager = scope.ServiceProvider.GetRequiredService<IContentManager>();
            var version = await contentManager.GetVersionAsync(oldVersionId);
            var result = await contentManager.RestoreAsync(await contentManager.LoadAsync(version.Clone()));

            Assert.True(result.Succeeded);
        }));

        // Assert: the restored content is stored, and the scope still knew that learner2 may not bring the instructor back.
        var draft = await _fixture.InTenantAsync(services => services.GetRequiredService<IContentManager>().GetAsync(courseId, VersionOptions.Latest));

        Assert.False(draft.Published);
        Assert.Equal("Before", draft.DisplayText);
        Assert.Equal(_fixture.InstructorId, Assert.Single(draft.Get<CoursePart>(nameof(CoursePart)).Staff).UserId);
    }

    [Fact]
    public async Task ACourseManager_ChangesStaffAndTheEnrollmentMode()
    {
        // Act
        await AsUserAsync("admin", async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = await contentManager.GetAsync(_fixture.OtherCourseId, VersionOptions.DraftRequired);

            course.Alter<CoursePart>(part =>
            {
                part.Staff = [new CourseStaffMember { UserId = _fixture.SpareLearnerId, Role = LearningConstants.CourseStaffRoles.Observer }];
                part.EnrollmentMode = EnrollmentMode.Approval;
            });

            await contentManager.UpdateAsync(course);
            await contentManager.PublishAsync(course);
        });

        // Assert
        var stored = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<IContentManager>().GetAsync(_fixture.OtherCourseId, VersionOptions.Published)).Get<CoursePart>(nameof(CoursePart)));
        Assert.Equal(EnrollmentMode.Approval, stored.EnrollmentMode);
        Assert.Contains(stored.Staff, member => member.UserId == _fixture.SpareLearnerId);
    }

    private async Task<string> SaveCourseAsync(string courseId, string title, string instructorId, Action<string> saved = null)
    {
        await AsUserAsync("admin", async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = courseId is null
                ? await contentManager.NewAsync(LearningConstants.ContentTypes.Course)
                : await contentManager.GetAsync(courseId, VersionOptions.DraftRequired);

            course.DisplayText = title;
            course.Alter<TitlePart>(part => part.Title = title);
            course.Alter<CoursePart>(part => part.Staff = [new CourseStaffMember { UserId = instructorId, Role = LearningConstants.CourseStaffRoles.Instructor }]);

            if (courseId is null)
            {
                await contentManager.CreateAsync(course, VersionOptions.Published);
            }
            else
            {
                await contentManager.UpdateAsync(course);
                await contentManager.PublishAsync(course);
            }

            courseId = course.ContentItemId;
            saved?.Invoke(course.ContentItemVersionId);
        });

        return courseId;
    }

    private Task<bool> AsUserAsync(string userName, Func<IServiceProvider, Task> work)
        => _fixture.InTenantAsync(async services =>
        {
            var userManager = services.GetRequiredService<UserManager<IUser>>();
            var user = await userManager.FindByNameAsync(userName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);

            services.GetRequiredService<IHttpContextAccessor>().HttpContext!.User = principal;

            await work(services);

            return true;
        });
}
