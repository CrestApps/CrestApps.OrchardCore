using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Coursework.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Coursework.AITools;

/// <summary>
/// Shows the signed-in learner their own submissions of a coursework item, as the coursework panel of the player does
/// (<see cref="CourseworkLearnerPanel"/>): status, grade and feedback, and whether they may hand work in now.
/// </summary>
internal sealed class GetMyCourseworkFeedbackTool : LearningToolBase
{
    public const string TheName = "getMyCourseworkFeedback";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Shows the signed-in learner their own submissions of a coursework item, newest first, with the status (handed in, graded, returned to hand in again), the score and the feedback, the due and closing dates, what the coursework takes, and whether they may hand work in now.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseworkId": { "type": "string", "description": "The coursework item's id (getMyLearningProgress and getMyNextLesson return the learner's items)." }
          },
          "required": ["courseworkId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var courseworkId = Read(arguments, "courseworkId");
        var coursework = courseworkId is null ? null : await services.GetRequiredService<ICourseworkContentSource>().GetPublishedAsync(courseworkId);

        if (coursework?.Has<CourseworkPart>() != true)
        {
            return $"Nothing was found: '{courseworkId}' is not a coursework item.";
        }

        var panel = new CourseworkPanelViewModel();
        var enrollment = await services.GetRequiredService<CourseworkLearnerPanel>().FillAsync(panel, UserIdOf(user), coursework, cancellationToken);

        if (enrollment is null)
        {
            return "Nothing was found: the learner is not enrolled in this coursework's course.";
        }

        var submissions = new List<object>();

        foreach (var submission in panel.Submissions)
        {
            var graded = submission.Status is SubmissionStatus.Graded or SubmissionStatus.Returned;

            submissions.Add(new
            {
                attempt = submission.Attempt,
                status = submission.Status.ToString(),
                submitted = await LocalAsync(services, submission.SubmittedUtc),
                late = submission.Late,
                score = submission.Status == SubmissionStatus.Graded ? submission.Score : null,
                points = submission.Status == SubmissionStatus.Graded ? submission.Points : null,
                maxPoints = submission.MaxPoints,
                choices = submission.Status == SubmissionStatus.Graded && panel.Rubric is not null
                    ? panel.Rubric.Criteria.Select(criterion => new
                    {
                        criterion = criterion.Title,
                        level = submission.RubricChoices.TryGetValue(criterion.Id ?? string.Empty, out var levelId) ? criterion.Levels.FirstOrDefault(level => level.Id == levelId)?.Title : null,
                    })
                    : null,
                feedback = graded ? submission.Feedback : null,
                files = submission.Files.Select(file => file.FileName),
            });
        }

        return Json(new
        {
            coursework = coursework.DisplayText,
            timeZone = await TimeZoneAsync(services),
            due = await LocalAsync(services, panel.Part.DueUtc),
            closes = await LocalAsync(services, panel.CloseUtc),
            closed = panel.Closed,
            takes = panel.Part.SubmissionType.ToString(),
            canSubmit = panel.CanSubmit,
            submissions,
        });
    }
}

/// <summary>
/// Hands in the signed-in learner's text-only coursework, as the coursework panel of the player does. Files are handed
/// in on the page.
/// </summary>
internal sealed class SubmitMyCourseworkTool : LearningToolBase
{
    public const string TheName = "submitMyCoursework";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Hands in the signed-in learner's typed answer for a coursework item that takes text. Files are handed in on the coursework page, not here. Work handed in after the due date is marked late.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseworkId": { "type": "string", "description": "The coursework item's id." },
            "text": { "type": "string", "description": "The learner's answer, as the learner wrote it." }
          },
          "required": ["courseworkId", "text"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var userId = UserIdOf(user);
        var learner = await services.GetRequiredService<CourseworkLearnerResolver>().ResolveAsync(userId, Read(arguments, "courseworkId"));

        if (learner is null)
        {
            return "Nothing was handed in: this is not a coursework item.";
        }

        var result = await services.GetRequiredService<ISubmissionService>().SubmitAsync(new SubmitCourseworkRequest
        {
            UserId = userId,
            CourseworkId = learner.Coursework.ContentItemId,
            Text = Read(arguments, "text"),
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was handed in: " + services.GetRequiredService<CourseworkErrorText>().ForLearner(result.Error).Value;
        }

        return Json(new
        {
            message = result.Submission.Late
                ? "Your work was handed in after the due date, so it is marked late."
                : "Your work was handed in.",
            coursework = learner.Coursework.DisplayText,
            attempt = result.Submission.Attempt,
            submitted = await LocalAsync(services, result.Submission.SubmittedUtc),
        });
    }
}
