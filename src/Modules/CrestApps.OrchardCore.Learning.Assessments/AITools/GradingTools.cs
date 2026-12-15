using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Assessments.AITools;

/// <summary>
/// Shows a course's gradebook as the Gradebook page does (<see cref="GradebookReader"/>): every learner (up to 500),
/// every graded item, the category breakdown and the course grade, as a percentage and on a grade scale when one is
/// chosen. Everyone with View learner records sees every course; course staff with Manage the courses you teach see the
/// courses they are staff of.
/// </summary>
internal sealed class GetCourseGradebookTool : LearningToolBase
{
    public const string TheName = "getCourseGradebook";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Shows a course's gradebook: every learner (up to 500) with the score of each graded item, the score of each grade category with the items it dropped, and the course grade as a percentage and, given a grade scale, its band and whether it passes. Only courses the user may see: every course with View learner records, otherwise, with Manage the courses you teach, the courses the user is staff of.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's content item id." },
            "scale": { "type": "string", "description": "Optional. A grade scale, by name or id, to show the course grade on (listRecords with kind gradeScale lists them)." }
          },
          "required": ["courseId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var reader = services.GetRequiredService<GradebookReader>();
        var scope = await reader.GetCourseScopeAsync(user);

        // Being named on a course is not enough: course staff read grades only with a Learning permission too, as for records.
        if (scope is { Count: 0 } || (scope is not null && !await IsAllowedAsync(services, user, LearningPermissions.ManageOwnCourses)))
        {
            return "Nothing was shown: the user may not see gradebooks. It needs 'ViewLearnerRecords', or 'ManageOwnCourses' and to be staff of a course.";
        }

        var courseId = Read(arguments, "courseId");
        var course = await services.GetRequiredService<ICourseStructureService>().GetCourseAsync(courseId);

        if (course is null)
        {
            return $"Nothing was shown: '{courseId}' is not a published course.";
        }

        if (scope is not null && !scope.Contains(course.ContentItemId))
        {
            return "Nothing was shown: the user may not see this course's gradebook. It needs 'ViewLearnerRecords', or 'ManageOwnCourses' and to be staff of the course.";
        }

        var scaleText = Read(arguments, "scale");
        var scales = await reader.ListScalesAsync(cancellationToken);
        var scale = scaleText is null
            ? null
            : scales.FirstOrDefault(candidate => candidate.ItemId == scaleText) ?? scales.FirstOrDefault(candidate => string.Equals(candidate.Name, scaleText, StringComparison.OrdinalIgnoreCase));

        if (scaleText is not null && scale is null)
        {
            return $"Nothing was shown: '{scaleText}' is not a grade scale. The scales are: {string.Join(", ", scales.Select(candidate => candidate.Name))}.";
        }

        var gradebook = await reader.ReadAsync(course, cancellationToken);
        var learners = new List<object>();

        foreach (var row in gradebook.Rows)
        {
            var grade = row.Breakdown.Grade;
            var band = grade is { } percent ? scale?.Find(percent) : null;

            learners.Add(new
            {
                learner = row.LearnerName,
                enrollment = row.Enrollment.Number,
                status = row.Enrollment.Status.ToString(),
                items = row.Items.Select(pair => new
                {
                    itemId = pair.Key,
                    state = pair.Value.State.ToString(),
                    score = pair.Value.Score,
                    passed = pair.Value.Passed,
                    dropped = row.Breakdown.IsDropped(pair.Key),
                }),
                categories = row.Breakdown.Categories.Select(category => new { id = category.CategoryId, score = category.Score }),
                gradePercent = grade,
                grade = band?.Label,
                passing = band?.Passing,
            });
        }

        return Json(new
        {
            course = course.DisplayText,
            courseId = course.ContentItemId,
            scale = scale?.Name,
            items = gradebook.Items.Select(item => new { id = item.Id, title = item.Title, weight = item.Weight }),
            categories = gradebook.Categories.Select(category => new { id = category.CategoryId, name = category.Name, weight = category.Weight }),
            truncated = gradebook.Truncated,
            learners,
        });
    }
}

/// <summary>
/// Lists the work waiting to be graded across the caller's courses, as the Grading page does (<see cref="GradingScope"/>
/// and <see cref="GradingQueue"/>): quiz attempts with open answers and coursework submissions, oldest first, never the
/// caller's own work, with the link to grade each.
/// </summary>
internal sealed class ListGradingQueueTool : LearningToolBase
{
    public const string TheName = "listGradingQueue";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the work waiting to be graded in the courses the user grades (every course with Grade assessments, otherwise the courses the user is a grader, instructor or assistant of): quiz attempts with open answers and coursework submissions, oldest first, never the user's own work, with the learner, the course, the item, when it was handed in and the link to grade it.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "page": { "type": "integer", "description": "Optional. The page, from 1." },
            "pageSize": { "type": "integer", "description": "Optional. 1 to 50; 20 by default." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var courses = await services.GetRequiredService<GradingScope>().GetCourseIdsAsync(user);

        if (courses is { Count: 0 })
        {
            return "Nothing was listed: the user grades no course. It needs 'GradeAssessments', or 'ManageOwnCourses' and to be a grader, instructor or assistant of a course.";
        }

        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);
        var pageSize = Math.Clamp(ReadInt(arguments, "pageSize") ?? 20, 1, 50);
        var result = await services.GetRequiredService<GradingQueue>().PageAsync(courses, UserIdOf(user), page, pageSize, cancellationToken);
        var names = await NamesAsync(services, result.Items.Select(item => item.UserId), cancellationToken);
        var courseStructure = services.GetRequiredService<ICourseStructureService>();
        var links = services.GetService<LinkGenerator>();
        var pathBase = new PathString(PathBase(services));
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = new List<object>();

        foreach (var item in result.Items)
        {
            if (item.CourseId is not null && !titles.ContainsKey(item.CourseId))
            {
                titles[item.CourseId] = (await courseStructure.GetCourseAsync(item.CourseId))?.DisplayText ?? item.CourseId;
            }

            rows.Add(new
            {
                kind = item.Kind,
                id = item.Id,
                learner = item.UserId is not null && names.TryGetValue(item.UserId, out var name) ? name : item.UserId,
                course = item.CourseId is not null ? titles[item.CourseId] : null,
                item = item.ItemTitle,
                reference = item.Reference,
                submitted = await LocalAsync(services, item.SubmittedUtc),
                link = links?.GetPathByAction(item.Action, item.Controller, new RouteValueDictionary(item.RouteValues) { ["area"] = item.Area }, pathBase),
            });
        }

        return Json(new
        {
            total = result.Count,
            page,
            truncated = page * pageSize < result.Count,
            timeZone = await TimeZoneAsync(services),
            items = rows,
        });
    }
}
