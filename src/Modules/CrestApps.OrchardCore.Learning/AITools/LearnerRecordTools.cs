using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AITools;

/// <summary>
/// Shows one person's learning as the Learning card of their user and staff profile does, with
/// <see cref="LearningPermissions.ViewLearnerRecords"/>: their courses with status, progress, due dates and completions.
/// </summary>
internal sealed class GetLearnerRecordTool : LearningToolBase
{
    public const string TheName = "getLearnerRecord";

    private const int MaxRows = 100;

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Shows one person's learning ('what training has Sam done?'): each course with its enrollment status, progress, due date and completion date, newest first, with counts of open and completed courses.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "person": { "type": "string", "description": "The person's user name, e-mail or user id, or 'me' for the signed-in user." }
          },
          "required": ["person"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.ViewLearnerRecords;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var person = Read(arguments, "person");
        var found = await FindPersonAsync(services, user, person, cancellationToken);

        if (found is null)
        {
            return $"Nothing was found: no single person has the user name, e-mail or id '{person}'.";
        }

        var summary = services.GetRequiredService<LearnerRecordSummaryService>();
        var enrollments = await summary.ListAsync(found.UserId, cancellationToken);
        var courses = new List<object>();

        foreach (var enrollment in enrollments.Take(MaxRows))
        {
            courses.Add(new
            {
                enrollmentId = enrollment.ItemId,
                number = enrollment.Number,
                course = await summary.GetCourseTitleAsync(enrollment),
                status = enrollment.Status.ToString(),
                progressPercent = enrollment.ProgressPercent,
                due = await LocalAsync(services, enrollment.DueUtc),
                accessEnds = await LocalAsync(services, enrollment.AccessEndsUtc),
                completed = await LocalAsync(services, enrollment.CompletedUtc),
                grade = enrollment.Grade,
                passed = enrollment.Passed,
            });
        }

        return Json(new
        {
            person = string.IsNullOrWhiteSpace(found.DisplayName) ? found.UserName : found.DisplayName,
            userName = found.UserName,
            timeZone = await TimeZoneAsync(services),
            total = enrollments.Count,
            open = enrollments.Count(enrollment => enrollment.IsOpen),
            completed = enrollments.Count(enrollment => enrollment.Status == Models.EnrollmentStatus.Completed),
            truncated = enrollments.Count > MaxRows,
            courses,
        });
    }
}

/// <summary>
/// Lists the learners whose course is overdue, within the caller's scope.
/// </summary>
internal sealed class ListOverdueLearnersTool : LearningToolBase
{
    public const string TheName = "listOverdueLearners";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the learners whose course is past its due date and not completed, soonest due first, with the course, the due date and the progress. Only learners the signed-in person may see are listed: everyone with View learner records, the learners of the courses the person teaches, or the people the person manages. It never lists answers or grades.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "take": { "type": "integer", "description": "Optional. The most learners to list, 1 to 50. The default is 20." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
        => LearnerRecordsAnswer.Write(await services.GetRequiredService<LearnerRecordsLister>().ListAsync(user, LearnerRecordsListKind.Overdue, 0, ReadInt(arguments, "take") ?? 20, cancellationToken));
}

/// <summary>
/// Lists the learners whose access to a course ends soon, within the caller's scope.
/// </summary>
internal sealed class ListLearnersExpiringSoonTool : LearningToolBase
{
    public const string TheName = "listLearnersExpiringSoon";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the learners whose access to a course they are still working on ends within the coming days, soonest first, with the course, when access ends and the progress. Only learners the signed-in person may see are listed: everyone with View learner records, the learners of the courses the person teaches, or the people the person manages.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "days": { "type": "integer", "description": "Optional. How many days ahead to look, 1 to 90. The default is 14." },
            "take": { "type": "integer", "description": "Optional. The most learners to list, 1 to 50. The default is 20." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
        => LearnerRecordsAnswer.Write(await services.GetRequiredService<LearnerRecordsLister>().ListAsync(user, LearnerRecordsListKind.ExpiringSoon, ReadInt(arguments, "days") ?? 14, ReadInt(arguments, "take") ?? 20, cancellationToken));
}

internal static class LearnerRecordsAnswer
{
    public static object Write(LearnerRecordsList list)
    {
        if (!list.Allowed)
        {
            return "Nothing was listed: the user isn't allowed to see other learners' records. It needs View learner records, a course the user teaches, or people the user manages.";
        }

        if (list.Rows.Count == 0)
        {
            return "No learner within the user's scope is on this list.";
        }

        return JsonSerializer.Serialize(new
        {
            timeZone = list.TimeZone,
            mayHaveMore = list.MayHaveMore,
            learners = list.Rows,
        }, JsonSerializerOptions.Web);
    }
}
