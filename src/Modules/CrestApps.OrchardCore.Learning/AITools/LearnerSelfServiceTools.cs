using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AITools;

/// <summary>
/// Searches the course catalog as the catalog page does, for a signed-in learner or a visitor
/// (<see cref="CommonPermissions.ViewContent"/>): published courses by text or category, with the link to each and
/// whether the person can enroll on its page.
/// </summary>
internal sealed class SearchCourseCatalogTool : LearningToolBase
{
    public const string TheName = "searchCourseCatalog";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Searches the course catalog by words in the title or by category, with each course's summary, dates, categories, link and whether the person can enroll: enrolled already, can enroll, asks for approval, needs an enrollment key typed on the course page, or closed to self-enrollment. Works for visitors too.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "Optional. Words in the course title." },
            "category": { "type": "string", "description": "Optional. A category, by name or id; its subcategories are included." },
            "page": { "type": "integer", "description": "Optional. The page, from 1." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override bool AllowsAnonymous => true;

    /// <inheritdoc />
    protected override Permission Permission => CommonPermissions.ViewContent;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var categoryText = Read(arguments, "category");
        string categoryId = null;

        if (categoryText is not null)
        {
            var tree = await services.GetRequiredService<CourseCategoryService>().GetTreeAsync();
            var node = tree.Find(categoryText) ?? tree.Nodes.FirstOrDefault(candidate => string.Equals(candidate.Name, categoryText, StringComparison.OrdinalIgnoreCase));

            if (node is null)
            {
                return $"Nothing was found: '{categoryText}' is not a course category. The categories are: {string.Join(", ", tree.Nodes.Select(candidate => candidate.Name))}.";
            }

            categoryId = node.Id;
        }

        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);
        var pager = new Pager(new PagerParameters { Page = page }, 20);
        var catalog = await services.GetRequiredService<CourseCatalogService>().BuildAsync(categoryId, Read(arguments, "text"), pager);
        var userId = UserIdOf(user);
        var selfEnrollment = services.GetServices<SelfEnrollmentMarker>().Any();
        var courseStructure = services.GetRequiredService<ICourseStructureService>();
        var enrollments = services.GetRequiredService<IEnrollmentStore>();
        var courses = new List<object>();

        foreach (var row in catalog.Courses)
        {
            var course = await courseStructure.GetCourseAsync(row.ContentItemId);
            var mode = course is not null && course.TryGet<CoursePart>(out var part) ? part.EnrollmentMode : EnrollmentMode.Closed;
            var enrolled = userId is not null && (await enrollments.ListByCourseForUserAsync(userId, row.ContentItemId, cancellationToken)).Any(enrollment => enrollment.UserId == userId && enrollment.IsOpen);

            courses.Add(new
            {
                id = row.ContentItemId,
                title = row.Title,
                code = row.Code,
                summary = row.Summary,
                starts = await LocalAsync(services, row.StartsUtc),
                ends = await LocalAsync(services, row.EndsUtc),
                categories = row.Categories,
                link = await DisplayUrlAsync(services, course),
                enrollment = Describe(enrolled, mode, selfEnrollment, userId is not null),
            });
        }

        return Json(new
        {
            total = catalog.Total,
            page,
            truncated = page * pager.PageSize < catalog.Total,
            timeZone = await TimeZoneAsync(services),
            categories = catalog.Categories.Select(category => category.Name),
            courses,
        });
    }

    private static string Describe(bool enrolled, EnrollmentMode mode, bool selfEnrollment, bool signedIn)
    {
        if (enrolled)
        {
            return "Enrolled already.";
        }

        if (!selfEnrollment || mode == EnrollmentMode.Closed)
        {
            return "Closed to self-enrollment: staff enroll people.";
        }

        if (!signedIn)
        {
            return "Sign in to enroll.";
        }

        return mode switch
        {
            EnrollmentMode.Open => "Can enroll.",
            EnrollmentMode.Approval => "Can ask to enroll; staff approve the request.",
            EnrollmentMode.Key => "Needs an enrollment key, typed on the course page.",
            _ => "Closed to self-enrollment: staff enroll people.",
        };
    }
}

/// <summary>
/// Enrolls the signed-in learner in a course that takes self-enrollment, as the Enroll button of the course page does:
/// at once, or as a request waiting for approval. It never takes an enrollment key: a course that needs one is enrolled
/// in on its page.
/// </summary>
internal sealed class EnrollMeInCourseTool : LearningToolBase
{
    public const string TheName = "enrollMeInCourse";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Enrolls the signed-in learner in a course that takes self-enrollment: at once, or as a request staff approve. A course that needs an enrollment key is not enrolled in here: the learner types the key on the course page, whose link is returned.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's id (searchCourseCatalog returns it)." }
          },
          "required": ["courseId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var courseId = Read(arguments, "courseId");
        var course = await services.GetRequiredService<ICourseStructureService>().GetCourseAsync(courseId);

        if (course is null)
        {
            return "Nothing was done: the course is not available.";
        }

        var mode = course.TryGet<CoursePart>(out var part) ? part.EnrollmentMode : EnrollmentMode.Closed;

        if (mode == EnrollmentMode.Key)
        {
            return Json(new
            {
                message = "Nothing was done: this course needs an enrollment key. Type it on the course page; never send it in the chat.",
                link = await DisplayUrlAsync(services, course),
            });
        }

        var result = await services.GetRequiredService<ISelfEnrollmentService>().EnrollAsync(UserIdOf(user), course.ContentItemId, enrollmentKey: null, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was done: " + services.GetRequiredService<LearningRefusalText>().GetSelfEnrollmentError(result.ErrorCode).Value;
        }

        var active = result.Enrollment.Status == EnrollmentStatus.Active;

        return Json(new
        {
            message = active
                ? "You are enrolled."
                : "Your request to enroll is sent. You can start once it is approved.",
            course = course.DisplayText,
            status = result.Enrollment.Status.ToString(),
            link = active ? $"{PathBase(services)}/learning/courses/{Uri.EscapeDataString(course.ContentItemId)}/play" : await DisplayUrlAsync(services, course),
        });
    }
}

/// <summary>
/// Lists the signed-in learner's completed courses, as their transcript page does, with the links each completion offers.
/// </summary>
internal sealed class GetMyTranscriptTool : LearningToolBase
{
    public const string TheName = "getMyTranscript";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the signed-in learner's completed courses, most recent first, with the completion date, grade, whether they passed, and the links each completion offers (a certificate, a credential).";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var records = services.GetRequiredService<LearnerOwnRecords>();
        var transcript = await records.GetTranscriptAsync(UserIdOf(user), cancellationToken);

        if (transcript.Count == 0)
        {
            return "The learner has not completed any course yet.";
        }

        var courses = new List<object>();

        foreach (var enrollment in transcript)
        {
            courses.Add(new
            {
                course = enrollment.Completion?.CourseTitle ?? enrollment.CourseId,
                completed = await LocalAsync(services, enrollment.CompletedUtc),
                grade = enrollment.Grade,
                passed = enrollment.Passed,
                links = (await records.GetCompletionLinksAsync(enrollment)).Select(link => new { text = link.Text, url = link.Url }),
            });
        }

        return Json(new
        {
            timeZone = await TimeZoneAsync(services),
            courses,
        });
    }
}

/// <summary>
/// Marks an item of the signed-in learner's course done, as the Mark as done button of the player does: only an item
/// completed by marking it done, that the learner may open now, in their own enrollment.
/// </summary>
internal sealed class MarkMyCourseItemDoneTool : LearningToolBase
{
    public const string TheName = "markMyCourseItemDone";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Marks an item of the signed-in learner's own course done, as the player's Mark as done button does. Only items completed by marking them done and open to the learner now; an acknowledgement is confirmed in the player itself.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's id (getMyLearningProgress returns it)." },
            "itemId": { "type": "string", "description": "The course item's id (getMyNextLesson returns it)." }
          },
          "required": ["courseId", "itemId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var records = services.GetRequiredService<LearnerOwnRecords>();
        var own = await records.FindOwnEnrollmentAsync(UserIdOf(user), Read(arguments, "courseId"), cancellationToken);
        var itemId = Read(arguments, "itemId");
        var enrollment = own is null ? null : await records.FindForProgressAsync(user, own.ItemId, itemId);

        if (enrollment is null)
        {
            return "Nothing was marked: the learner is not enrolled in this course, or the item is not one they can open now.";
        }

        var update = await services.GetRequiredService<ILearnerProgressService>().MarkDoneAsync(enrollment, itemId, cancellationToken);

        if (update.RefusedReason is not null)
        {
            return "Nothing was marked: " + services.GetRequiredService<LearningRefusalText>().Get(update.RefusedReason)?.Value;
        }

        return Json(new
        {
            message = update.CourseCompleted ? "The item is done, and the course is completed." : "The item is done.",
            progressPercent = update.Enrollment?.ProgressPercent ?? enrollment.ProgressPercent,
            courseCompleted = update.CourseCompleted,
        });
    }
}
