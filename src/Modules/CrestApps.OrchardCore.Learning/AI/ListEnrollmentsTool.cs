using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Lists the enrollments the signed-in user may see, as the enrollments page does.
/// </summary>
internal sealed class ListEnrollmentsTool : LearningAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listEnrollments";

    private const string NeedsReview = "NeedsReview";

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "course": { "type": "string", "description": "Only this course: its title or id." },
            "person": { "type": "string", "description": "Only this learner: the user name, email address or name, or 'me' for the signed-in user." },
            "status": { "type": "string", "enum": ["Pending", "Active", "Suspended", "Completed", "Expired", "Withdrawn", "NeedsReview"], "description": "Pending waits for approval; Expired means that the access ended; NeedsReview means completed with a result that changed afterwards." },
            "number": { "type": "string", "description": "Only the enrollment with this number, such as E000012." },
            "overdue": { "type": "boolean", "description": "Only active enrollments whose due date has passed." },
            "dueBefore": { "type": "string", "description": "Only enrollments due before this time: {{DeadlineFormats}}." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "How many a page has." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists course enrollments and how many there are: who is enrolled in which course, with status, progress, due date, access end, completion and grade. Newest first, or soonest due first with overdue or dueBefore. Filter by course, person, status, number or due date. It lists only the enrollments the user may see: all of them, or those of the courses they are staff of.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was listed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (query, problem) = await ReadQueryAsync(arguments, services, caller, cancellationToken);

        if (problem is not null)
        {
            return Refuse(problem);
        }

        var (page, pageSize) = AIModuleTools.ReadPaging(arguments);

        if (await services.GetRequiredService<EnrollmentListService>().PageAsync(caller, query, page, pageSize) is not { } result)
        {
            return Refuse("the user is not on the staff of any course.");
        }

        return AIModuleTools.Json(new
        {
            total = result.Count,
            page,
            pageSize,
            enrollments = await DescribeAsync(services, result.Items),
            more = page * pageSize < result.Count ? true : (bool?)null,
        });
    }

    private static async Task<(EnrollmentQuery Query, string Problem)> ReadQueryAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var records = services.GetRequiredService<LearningAIRecords>();
        var query = new EnrollmentQuery { Number = AIModuleTools.ReadString(arguments, "number") };

        if (AIModuleTools.ReadString(arguments, "status") is { } status)
        {
            if (string.Equals(status, NeedsReview, StringComparison.OrdinalIgnoreCase))
            {
                query.NeedsReview = true;
            }
            else if (Enum.TryParse<EnrollmentStatus>(status, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            {
                query.Status = parsed;
            }
            else
            {
                return (null, $"'{status}' is not a status. Use Pending, Active, Suspended, Completed, Expired, Withdrawn or NeedsReview.");
            }
        }

        if (!AIModuleTools.TryReadBool(arguments, "overdue", out var overdue))
        {
            return (null, "overdue must be true or false.");
        }

        var (isValid, dueBefore) = await LocalTimeArguments.ReadDeadlineAsync(services.GetRequiredService<ILocalClock>(), AIModuleTools.ReadString(arguments, "dueBefore"));

        if (!isValid)
        {
            return (null, $"give dueBefore as {DeadlineFormats}.");
        }

        if (overdue == true)
        {
            if (query.NeedsReview == true || query.Status is not (null or EnrollmentStatus.Active))
            {
                return (null, "only active enrollments are overdue. Leave out status or overdue.");
            }

            var now = services.GetRequiredService<IClock>().UtcNow;

            query.Status = EnrollmentStatus.Active;
            dueBefore = dueBefore < now ? dueBefore : now;
        }

        query.DueBeforeUtc = dueBefore;
        query.Order = dueBefore is null ? default : EnrollmentOrder.DueSoonest;

        if (AIModuleTools.ReadString(arguments, "course") is { } courseText)
        {
            // Someone who sees only their own courses isn't told the titles of others.
            var visible = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, LearningPermissions.ViewEnrollments)
                ? null
                : await services.GetRequiredService<ICourseStructureService>().GetStaffCourseIdsAsync(UserIdOf(caller));
            var (course, problem) = await records.FindCourseAsync(courseText, visible, cancellationToken);

            if (course is null)
            {
                return (null, problem);
            }

            query.CourseId = course.ContentItemId;
        }

        if (AIModuleTools.ReadString(arguments, "person") is { } personText)
        {
            var (person, problem) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(personText, caller, cancellationToken);

            if (person is null)
            {
                return (null, problem);
            }

            query.UserId = person.UserId;
        }

        return (query, null);
    }
}
