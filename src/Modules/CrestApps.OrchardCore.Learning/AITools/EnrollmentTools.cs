using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.AITools;

/// <summary>
/// Lists enrollments as the Enrollments page does, within the caller's scope: everyone with View enrollments, otherwise
/// the enrollments of the courses the caller teaches or assists on.
/// </summary>
internal sealed class ListEnrollmentsTool : EnrollmentToolBase
{
    public const string TheName = "listEnrollments";

    private const string NeedsReview = "NeedsReview";

    private const string NotAllowed = "Nothing was listed: the user may not see enrollments. It needs 'ViewEnrollments', or 'ManageOwnCourses' and to be staff of a course.";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists enrollments, newest first, filtered by course, person, status, number or 'needs review' (a completed enrollment whose result changed after completion), with their total: the total for a courseId is how many enrollments that course has. Only enrollments the user may see are listed: every one with View enrollments, otherwise, with Manage the courses you teach, those of the courses the user is staff of.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "Optional. The course's content item id (findCourses returns it)." },
            "person": { "type": "string", "description": "Optional. The learner's user name, e-mail or user id, or 'me' for the signed-in user." },
            "status": { "type": "string", "enum": ["Pending", "Active", "Suspended", "Completed", "Expired", "Withdrawn", "NeedsReview"], "description": "Optional. Pending is waiting for approval; Expired is access ended; NeedsReview lists completed enrollments whose result changed." },
            "number": { "type": "string", "description": "Optional. One enrollment number." },
            "page": { "type": "integer", "description": "Optional. The page, from 1." },
            "pageSize": { "type": "integer", "description": "Optional. 1 to 50; 20 by default." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // Being named on a course is not enough: course staff list enrollments only with a Learning permission too, as for records.
        if (!await IsAllowedAsync(services, user, LearningPermissions.ViewEnrollments) && !await IsAllowedAsync(services, user, LearningPermissions.ManageOwnCourses))
        {
            return NotAllowed;
        }

        var status = Read(arguments, "status");
        var query = new EnrollmentQuery
        {
            CourseId = Read(arguments, "courseId"),
            Number = Read(arguments, "number"),
        };

        if (status is not null)
        {
            if (string.Equals(status, NeedsReview, StringComparison.OrdinalIgnoreCase))
            {
                query.NeedsReview = true;
            }
            else if (Enum.TryParse<EnrollmentStatus>(status, ignoreCase: true, out var parsed))
            {
                query.Status = parsed;
            }
            else
            {
                return $"Nothing was listed: '{status}' is not a status. Use Pending, Active, Suspended, Completed, Expired, Withdrawn or NeedsReview.";
            }
        }

        if (Read(arguments, "person") is { } person)
        {
            var found = await FindPersonAsync(services, user, person, cancellationToken);

            if (found is null)
            {
                return $"Nothing was listed: no single person has the user name, e-mail or id '{person}'.";
            }

            query.UserId = found.UserId;
        }

        var pageSize = Math.Clamp(ReadInt(arguments, "pageSize") ?? 20, 1, 50);
        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);
        var result = await services.GetRequiredService<EnrollmentListService>().PageAsync(user, query, page, pageSize);

        if (result is null)
        {
            return NotAllowed;
        }

        var (count, items) = result.Value;
        var rows = new List<object>();

        foreach (var enrollment in items)
        {
            rows.Add(await SummarizeAsync(services, enrollment, cancellationToken));
        }

        return Json(new
        {
            total = count,
            page,
            truncated = page * pageSize < count,
            timeZone = await TimeZoneAsync(services),
            enrollments = rows,
        });
    }
}

/// <summary>
/// Reads one enrollment as its detail page does, with <see cref="LearningPermissions.ViewLearnerRecords"/> on it:
/// status, grants, dates, item-by-item progress, grade, review flag with the actions the review offers, and history.
/// </summary>
internal sealed class GetEnrollmentTool : EnrollmentToolBase
{
    public const string TheName = "getEnrollment";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Reads one enrollment: learner, course, status, the grants that give access, dates, item-by-item progress, grade, whether staff must approve its completion, the 'needs review' flag with the actions the review offers, and the status history.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." }
          },
          "required": ["enrollmentId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = Read(arguments, "enrollmentId");
        var enrollment = await FindEnrollmentAsync(services, id, cancellationToken);

        if (enrollment is null)
        {
            return $"Nothing was found: no enrollment has the id or number '{id}'.";
        }

        if (!await IsAllowedAsync(services, user, LearningPermissions.ViewLearnerRecords, enrollment))
        {
            return "Nothing was shown: the user may not see this learner's record. It needs 'ViewLearnerRecords', or to be staff of the course.";
        }

        var courseStructure = services.GetRequiredService<ICourseStructureService>();
        var course = await courseStructure.GetCourseAsync(enrollment.CourseId);
        var outline = course is null ? null : await courseStructure.GetOutlineAsync(course);
        var progress = await services.GetRequiredService<ILearnerProgressService>().GetAsync(enrollment.ItemId, cancellationToken);
        var names = await NamesAsync(services, enrollment.History.Select(change => change.Actor).Append(enrollment.UserId).Append(enrollment.Review?.ClearedBy).Concat(progress?.Items.Select(item => item.CompletedBy) ?? []), cancellationToken);
        var sources = services.GetRequiredService<IOptions<EnrollmentSourceOptions>>().Value.Sources;
        var canManage = await IsAllowedAsync(services, user, LearningPermissions.ManageEnrollments, enrollment);
        var userId = UserIdOf(user);

        var part = course is not null && course.TryGet<CoursePart>(out var coursePart) ? coursePart : null;
        var needsStaffApproval = enrollment.Status == EnrollmentStatus.Active
            && part is not null
            && part.CompletionCriteria.Any(rule => rule.Name == LearningRuleNames.StaffApproval)
            && !enrollment.Properties.ContainsKey(LearningRuleNames.StaffApprovalProperty);

        var items = new List<object>();

        foreach (var entry in outline?.Entries.Where(entry => !entry.Inline) ?? [])
        {
            var itemProgress = progress?.Find(entry.Item.ContentItemId);

            items.Add(new
            {
                section = entry.Section?.Title,
                itemId = entry.Item.ContentItemId,
                title = entry.Item.DisplayText,
                kind = entry.Part?.Kind,
                required = entry.Required,
                state = (itemProgress?.State ?? CourseItemState.NotStarted).ToString(),
                completed = await LocalAsync(services, itemProgress?.CompletedUtc),
                score = itemProgress?.Score,
                passed = itemProgress?.Passed,
                attempts = itemProgress?.Attempts ?? 0,
                completedBy = itemProgress?.CompletedBy is { } by && names.TryGetValue(by, out var byName) ? byName : null,
                completionReason = itemProgress?.CompletionReason,
            });
        }

        var history = new List<object>();

        foreach (var change in enrollment.History)
        {
            history.Add(new
            {
                from = change.From.ToString(),
                to = change.To.ToString(),
                at = await LocalAsync(services, change.ChangedUtc),
                by = change.Actor is not null && names.TryGetValue(change.Actor, out var actor) ? actor : change.Actor,
                reason = change.Reason,
            });
        }

        var grants = new List<object>();

        foreach (var grant in enrollment.Grants)
        {
            grants.Add(new
            {
                source = sources.TryGetValue(grant.Source ?? string.Empty, out var source) ? source?.Value ?? grant.Source : grant.Source,
                granted = await LocalAsync(services, grant.GrantedUtc),
                accessEnds = await LocalAsync(services, grant.AccessEndsUtc),
            });
        }

        var reviewActions = new List<object>();

        if (enrollment.NeedsReview && canManage)
        {
            foreach (var provider in services.GetServices<IEnrollmentReviewActionProvider>())
            {
                foreach (var action in await provider.GetActionsAsync(enrollment, cancellationToken))
                {
                    reviewActions.Add(new { text = action.Text, hint = action.Hint, link = action.Url, confirmation = action.Confirmation });
                }
            }
        }

        return Json(new
        {
            enrollment = await SummarizeAsync(services, enrollment, cancellationToken),
            timeZone = await TimeZoneAsync(services),
            enrolled = await LocalAsync(services, enrollment.CreatedUtc),
            started = await LocalAsync(services, enrollment.StartedUtc),
            lastActivity = await LocalAsync(services, enrollment.LastActivityUtc),
            cycle = enrollment.Cycle,
            grade = enrollment.Grade,
            passed = enrollment.Passed,
            grants,
            items,
            canManage,
            needsStaffApproval,
            approvalRole = needsStaffApproval ? CompletionApprovers.RoleOf(part) : null,
            canApproveCompletion = needsStaffApproval && canManage && CompletionApprovers.MayApprove(part, userId),
            review = enrollment.Review is null ? null : new
            {
                reason = enrollment.Review.Reason,
                itemId = enrollment.Review.ItemId,
                previousScore = enrollment.Review.PreviousScore,
                newScore = enrollment.Review.NewScore,
                flagged = await LocalAsync(services, enrollment.Review.FlaggedUtc),
                cleared = await LocalAsync(services, enrollment.Review.ClearedUtc),
                clearedBy = enrollment.Review.ClearedBy is { } clearedBy && names.TryGetValue(clearedBy, out var clearedByName) ? clearedByName : null,
                clearNote = enrollment.Review.ClearNote,
            },
            reviewActions,
            reviewNote = enrollment.NeedsReview && canManage
                ? "The review actions run with these tools: reverseEnrollmentCredits, revokeCertificateFromReview and revokeCredentialAward; clearEnrollmentReview clears the flag once the result is dealt with."
                : null,
            history,
        });
    }
}

/// <summary>
/// Enrolls people in a course as the New enrollment page does: a manual grant per person, with the access end, due date
/// and "skip prerequisites" of the page. Course staff enroll only into the courses they teach or assist on.
/// </summary>
internal sealed class EnrollLearnersTool : EnrollmentToolBase
{
    public const string TheName = "enrollLearners";

    private const int MaxPeople = 50;

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Enrolls one or more people (up to 50) in a course, each with a manual grant, an optional access end and due date, and optionally skipping the prerequisites. A person already enrolled keeps the enrollment, which gets this grant too.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's content item id." },
            "people": { "type": "array", "items": { "type": "string" }, "description": "The learners: user names, e-mails or user ids, or 'me' for the signed-in user." },
            "accessEnds": { "type": "string", "description": "Optional. When access ends, 'yyyy-MM-ddTHH:mm' in the user's time zone; a day alone means the end of that day." },
            "due": { "type": "string", "description": "Optional. The due date, 'yyyy-MM-ddTHH:mm' in the user's time zone; a day alone means the end of that day." },
            "ignorePrerequisites": { "type": "boolean", "description": "Optional. Enroll even when a person does not meet the course's prerequisites (courses, certifications or skills)." }
          },
          "required": ["courseId", "people"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var listService = services.GetRequiredService<EnrollmentListService>();
        var enrollable = await listService.GetEnrollableCourseIdsAsync(user);

        if (enrollable is { Count: 0 })
        {
            return "Nothing was done: the user may not enroll people. It needs 'ManageEnrollments', or to teach or assist on a course.";
        }

        var courseId = Read(arguments, "courseId");

        if (courseId is null)
        {
            return "Nothing was done: give the courseId.";
        }

        if (!await IsAllowedAsync(services, user, LearningPermissions.ManageEnrollments, new LearningCourseResource(courseId)))
        {
            return "Nothing was done: the user may not enroll people in this course.";
        }

        var people = ReadList(arguments, "people") ?? [];

        if (people.Count == 0)
        {
            return "Nothing was done: give the people to enroll.";
        }

        if (people.Count > MaxPeople)
        {
            return $"Nothing was done: enroll at most {MaxPeople} people at a time.";
        }

        var accessEnds = await ReadLocalTimeAsync(services, arguments, "accessEnds");
        var due = await ReadLocalTimeAsync(services, arguments, "due");

        if (!accessEnds.Valid || !due.Valid)
        {
            return "Nothing was done: write the dates as 'yyyy-MM-dd' or 'yyyy-MM-ddTHH:mm'.";
        }

        var callerId = UserIdOf(user);
        var enrollmentService = services.GetRequiredService<IEnrollmentService>();
        var results = new List<object>();

        foreach (var person in people)
        {
            var found = await FindPersonAsync(services, user, person, cancellationToken);

            if (found is null)
            {
                results.Add(new { person, enrolled = false, message = "No single person has this user name, e-mail or id." });

                continue;
            }

            var result = await enrollmentService.EnrollAsync(new EnrollmentRequest
            {
                UserId = found.UserId,
                CourseId = courseId,
                Source = LearningConstants.EnrollmentSources.Manual,
                SourceId = "Manual:" + callerId,
                AccessEndsUtc = accessEnds.Utc,
                DueUtc = due.Utc,
                IgnorePrerequisites = ReadBool(arguments, "ignorePrerequisites") == true,
                Actor = callerId,
            }, cancellationToken);

            results.Add(result.Succeeded
                ? new
                {
                    person,
                    enrolled = true,
                    message = result.Created ? "Enrolled." : "Already enrolled; the enrollment now has this grant too.",
                    enrollmentId = result.Enrollment.ItemId,
                    number = result.Enrollment.Number,
                    status = result.Enrollment.Status.ToString(),
                }
                : new { person, enrolled = false, message = ErrorText(services, result.ErrorCode) });
        }

        return Json(new { results });
    }
}

/// <summary>
/// Approves a pending enrollment request, as the enrollment page's Approve button does.
/// </summary>
internal sealed class ApproveEnrollmentTool : EnrollmentToolBase
{
    public const string TheName = "approveEnrollment";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Approves a pending enrollment request, which gives the learner access to the course and tells them.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." }
          },
          "required": ["enrollmentId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (enrollment, refusal) = await FindManagedAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var result = await services.GetRequiredService<IEnrollmentService>().ApproveAsync(enrollment.ItemId, UserIdOf(user), cancellationToken);

        return await AnswerAsync(services, result, "The enrollment is approved.", cancellationToken);
    }
}

/// <summary>
/// Declines a pending enrollment request with a reason the learner is told, as the enrollment page's Reject button does.
/// </summary>
internal sealed class RejectEnrollmentTool : EnrollmentToolBase
{
    public const string TheName = "rejectEnrollment";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Declines a pending enrollment request, with a reason the learner is told.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." },
            "reason": { "type": "string", "description": "Why the request is declined; the learner is told." }
          },
          "required": ["enrollmentId", "reason"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (enrollment, refusal) = await FindManagedAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var result = await services.GetRequiredService<IEnrollmentService>().RejectAsync(enrollment.ItemId, UserIdOf(user), Read(arguments, "reason"), cancellationToken);

        return await AnswerAsync(services, result, "The enrollment is rejected.", cancellationToken);
    }
}

/// <summary>
/// Suspends, withdraws, reactivates or completes an enrollment with a reason, as the enrollment page's status buttons do.
/// </summary>
internal sealed class SetEnrollmentStatusTool : EnrollmentToolBase
{
    public const string TheName = "setEnrollmentStatus";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Suspends, withdraws, reactivates or completes an enrollment, with a reason kept in its history. Changes the enrollment's state allows only.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." },
            "status": { "type": "string", "enum": ["Active", "Suspended", "Withdrawn", "Completed"], "description": "The new status: Active reactivates a suspended enrollment." },
            "reason": { "type": "string", "description": "Why; kept in the enrollment's history." }
          },
          "required": ["enrollmentId", "status", "reason"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var text = Read(arguments, "status");

        if (!Enum.TryParse<EnrollmentStatus>(text, ignoreCase: true, out var status) || status is EnrollmentStatus.Pending or EnrollmentStatus.Expired)
        {
            return $"Nothing was changed: '{text}' is not a status to set. Use Active, Suspended, Withdrawn or Completed.";
        }

        var (enrollment, refusal) = await FindManagedAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var result = await services.GetRequiredService<IEnrollmentService>().ChangeStatusAsync(enrollment.ItemId, status, UserIdOf(user), Read(arguments, "reason"), cancellationToken);

        return await AnswerAsync(services, result, "The enrollment is changed.", cancellationToken);
    }
}

/// <summary>
/// Changes when access ends and the due date, with a reason, as the enrollment page's Extend form does.
/// </summary>
internal sealed class ExtendEnrollmentTool : EnrollmentToolBase
{
    public const string TheName = "extendEnrollment";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Changes when an enrollment's access ends and its due date, with a reason. A new access end is added as a manual grant; an enrollment whose access ended becomes active again when the new end is later.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." },
            "accessEnds": { "type": "string", "description": "Optional. The new access end, 'yyyy-MM-ddTHH:mm' in the user's time zone; a day alone means the end of that day." },
            "due": { "type": "string", "description": "Optional. The new due date, 'yyyy-MM-ddTHH:mm' in the user's time zone; a day alone means the end of that day." },
            "reason": { "type": "string", "description": "Why; kept in the enrollment's history." }
          },
          "required": ["enrollmentId", "reason"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var accessEnds = await ReadLocalTimeAsync(services, arguments, "accessEnds");
        var due = await ReadLocalTimeAsync(services, arguments, "due");

        if (!accessEnds.Valid || !due.Valid)
        {
            return "Nothing was changed: write the dates as 'yyyy-MM-dd' or 'yyyy-MM-ddTHH:mm'.";
        }

        if (!accessEnds.Given && !due.Given)
        {
            return "Nothing was changed: give the new accessEnds, the new due date, or both.";
        }

        var (enrollment, refusal) = await FindManagedAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var result = await services.GetRequiredService<IEnrollmentService>().ExtendAsync(enrollment.ItemId, accessEnds.Utc, due.Utc, UserIdOf(user), Read(arguments, "reason"), cancellationToken);

        return await AnswerAsync(services, result, "The dates are changed.", cancellationToken);
    }
}

/// <summary>
/// Gives the staff approval a course's completion criteria wait for, as the enrollment page's Approve completion button
/// does. Only course staff in the role the course names may give it.
/// </summary>
internal sealed class ApproveCourseCompletionTool : EnrollmentToolBase
{
    public const string TheName = "approveCourseCompletion";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Gives the staff approval a course's completion waits for. The course completes at once when the learner meets the other criteria. Only course staff in the role the course names may approve.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." }
          },
          "required": ["enrollmentId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (enrollment, refusal) = await FindManagedAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var update = await services.GetRequiredService<ILearnerProgressService>().ApproveCompletionAsync(enrollment, UserIdOf(user), cancellationToken);

        if (update.RefusedReason is not null)
        {
            return "Nothing was approved: " + RefusalText(services, update.RefusedReason);
        }

        return Json(new
        {
            message = update.CourseCompleted
                ? "The completion is approved and the course is completed."
                : "The completion is approved. The course completes when the learner meets the other criteria.",
            enrollment = await SummarizeAsync(services, update.Enrollment ?? enrollment, cancellationToken),
        });
    }
}

/// <summary>
/// Clears the "needs review" flag of a completed enrollment whose result changed, with a note, as the enrollment page's
/// Clear review button does.
/// </summary>
internal sealed class ClearEnrollmentReviewTool : EnrollmentToolBase
{
    public const string TheName = "clearEnrollmentReview";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Clears the 'needs review' flag of a completed enrollment whose result changed after completion, with a note. Deal with the certificate, credits or credential first (getEnrollment lists the review actions).";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." },
            "note": { "type": "string", "description": "What was decided; kept with the review." }
          },
          "required": ["enrollmentId", "note"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (enrollment, refusal) = await FindManagedAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var result = await services.GetRequiredService<IEnrollmentService>().ClearReviewAsync(enrollment.ItemId, UserIdOf(user), Read(arguments, "note"), cancellationToken);

        return await AnswerAsync(services, result, "The review is cleared.", cancellationToken);
    }
}

/// <summary>
/// Marks one course item complete for a learner with a reason (a staff override), as the enrollment page's Complete
/// item form does.
/// </summary>
internal sealed class CompleteCourseItemForLearnerTool : EnrollmentToolBase
{
    public const string TheName = "completeCourseItemForLearner";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Marks one course item complete for a learner, with a reason kept on the item (a staff override). It may complete the course.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." },
            "itemId": { "type": "string", "description": "The course item's content item id (getEnrollment lists them)." },
            "reason": { "type": "string", "description": "Why the item is marked complete." }
          },
          "required": ["enrollmentId", "itemId", "reason"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var itemId = Read(arguments, "itemId");

        if (itemId is null)
        {
            return "Nothing was changed: give the itemId.";
        }

        var (enrollment, refusal) = await FindManagedAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var update = await services.GetRequiredService<ILearnerProgressService>().CompleteItemAsync(enrollment, itemId, UserIdOf(user), Read(arguments, "reason"), cancellationToken);

        if (update.RefusedReason is not null)
        {
            return "Nothing was changed: the item was not marked complete. " + RefusalText(services, update.RefusedReason);
        }

        return Json(new
        {
            message = update.CourseCompleted ? "The item is marked complete, and the course is completed." : "The item is marked complete.",
            enrollment = await SummarizeAsync(services, update.Enrollment ?? enrollment, cancellationToken),
        });
    }
}
