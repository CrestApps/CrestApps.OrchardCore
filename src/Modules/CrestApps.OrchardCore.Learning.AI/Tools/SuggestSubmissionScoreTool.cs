using System.Security.Claims;
using CrestApps.OrchardCore.Learning.AI.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AI.Tools;

/// <summary>
/// Suggests a score and feedback for a coursework submission, as the Suggest a score button of the grading page does
/// (<see cref="EssayScoringAssistant"/>): only for a grader of the learner's course with Use scoring help. Nothing is
/// graded; the grader's next grade of the submission records that AI helped.
/// </summary>
internal sealed class SuggestSubmissionScoreTool : LearningToolBase
{
    public const string TheName = "suggestSubmissionScore";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Suggests a score (a level for each rubric criterion, or points) and feedback for a coursework submission's text, for the grader to confirm. Nothing is graded: show the suggestion to the grader and grade with gradeCourseworkSubmission once they agree; that grade records that AI helped.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "submissionId": { "type": "string", "description": "The submission's id." }
          },
          "required": ["submissionId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningAIPermissions.UseScoringHelp;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = Read(arguments, "submissionId");
        var result = await services.GetRequiredService<EssayScoringAssistant>().SuggestForSubmissionAsync(user, id, cancellationToken);

        return result.Error switch
        {
            null => Json(new
            {
                points = result.Suggestion.Points,
                choices = result.Suggestion.Choices.Select(choice => new { criterionId = choice.Key, levelId = choice.Value }),
                feedback = result.Suggestion.Feedback,
                note = "A suggestion only: nothing is graded. Show it to the grader and grade with gradeCourseworkSubmission once they agree; that grade records that AI helped.",
            }),
            EssayScoringResult.NotFound => $"Nothing was suggested: no submission '{id}' the user may grade was found. Graders grade the work of their own courses, never their own work.",
            EssayScoringResult.NoModel => "Nothing was suggested: no AI model is set up for scoring on this site. Grade the work yourself.",
            EssayScoringResult.NoText => "Nothing was suggested: this work has no text to read. Grade the work yourself.",
            _ => "Nothing was suggested: the model's answer could not be used. Try again, or grade the work yourself.",
        };
    }
}
