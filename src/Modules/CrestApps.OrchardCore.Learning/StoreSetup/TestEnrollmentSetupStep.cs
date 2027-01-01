using System.Security.Claims;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.StoreSetup;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.StoreSetup;

/// <summary>
/// The setup guide's look at a course through a learner's eyes: the owner enrolls themselves and takes it. It is done once
/// anyone is enrolled in a course.
/// </summary>
internal sealed class TestEnrollmentSetupStep : IStoreSetupStep
{
    private const string CourseField = "course";

    private readonly IEnrollmentService _enrollments;
    private readonly IEnrollmentStore _store;
    private readonly CourseLookup _courses;
    private readonly LearningRefusalText _refusals;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public TestEnrollmentSetupStep(
        IEnrollmentService enrollments,
        IEnrollmentStore store,
        CourseLookup courses,
        LearningRefusalText refusals,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IStringLocalizer<TestEnrollmentSetupStep> stringLocalizer)
    {
        _enrollments = enrollments;
        _store = store;
        _courses = courses;
        _refusals = refusals;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public string Name
        => "test-enrollment";

    public int Order
        => 75;

    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var (count, _) = await _store.PageAsync(new EnrollmentQuery(), 1, 1, cancellationToken);
        var courses = count > 0 ? [] : (await _courses.ListCoursesAsync(SetupCourses.Maximum, cancellationToken)).Where(course => course.Published).ToArray();

        return new StoreSetupStepDescription
        {
            Title = S["Take your course as a learner"],
            Description = count > 0
                ? S["Open 'My learning' to take the course as your learners do: start it, complete it, and get its certificate."]
                : courses.Length == 0
                    ? S["Publish a course first, then enroll yourself here to see what your learners see."]
                    : S["Enroll yourself, without paying, to see what your learners see: the player, the progress and the certificate at the end."],
            IsDone = count > 0,
            Status = count == 0 ? null : S.Plural(count, "1 person is enrolled.", "{0} people are enrolled."),
            Url = count == 0 ? null : "~/learning",
            UrlText = S["My learning"],
            ActionText = courses.Length == 0 ? null : S["Enroll me"],
            Fields = courses.Length < 2
                ? []
                : [SetupCourses.Field(CourseField, S["Course"], courses)],
        };
    }

    public async Task<StoreSetupActionResult> RunAsync(StoreSetupActionContext context, CancellationToken cancellationToken = default)
    {
        if (!await _authorizationService.AuthorizeAsync(context.User, LearningPermissions.ManageEnrollments))
        {
            return StoreSetupActionResult.Failure(S["You need the 'Manage enrollments' permission to enroll someone."]);
        }

        var courseId = context.GetValue(CourseField)
            ?? (await _courses.ListCoursesAsync(SetupCourses.Maximum, cancellationToken)).FirstOrDefault(course => course.Published)?.ContentItemId;
        var course = courseId is null ? null : await _contentManager.GetAsync(courseId, VersionOptions.Published);

        if (course is null || !(await _courses.ListCourseTypesAsync()).Contains(course.ContentType, StringComparer.Ordinal))
        {
            return StoreSetupActionResult.Failure(S["Choose a published course."]);
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _enrollments.EnrollAsync(new EnrollmentRequest
        {
            UserId = userId,
            CourseId = course.ContentItemId,
            Source = LearningConstants.EnrollmentSources.Manual,
            Actor = userId,
            IgnorePrerequisites = true,
        }, cancellationToken);

        return result.Succeeded
            ? StoreSetupActionResult.Success(S["You are enrolled in '{0}'. Open 'My learning' to take it.", course.DisplayText])
            : StoreSetupActionResult.Failure(_refusals.Get(result.ErrorCode));
    }
}
