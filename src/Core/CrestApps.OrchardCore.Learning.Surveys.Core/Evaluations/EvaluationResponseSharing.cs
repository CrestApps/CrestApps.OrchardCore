using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Shows learners what their manager answered about a course, when the rule shares it: the learner may read the response,
/// and the panel of the completed course links to it.
/// </summary>
public sealed class EvaluationResponseSharing : ISurveyResponseReader, ICourseCompletionLinkProvider
{
    private readonly ICatalog<EvaluationRule> _rules;
    private readonly EnrollmentStore _enrollments;
    private readonly ISurveyResponseQueries _responses;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationResponseSharing"/> class.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="enrollments">The enrollments.</param>
    /// <param name="responses">The survey responses.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public EvaluationResponseSharing(
        ICatalog<EvaluationRule> rules,
        EnrollmentStore enrollments,
        ISurveyResponseQueries responses,
        IStringLocalizer<EvaluationResponseSharing> stringLocalizer)
    {
        _rules = rules;
        _enrollments = enrollments;
        _responses = responses;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<bool> CanReadAsync(ClaimsPrincipal user, Survey survey, SurveyResponse response, CancellationToken cancellationToken = default)
    {
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId)
            || LearningSurveyContexts.EvaluatedEnrollmentIdOf(response) is not { Length: > 0 } enrollmentId
            || !await IsSharedAsync(response, cancellationToken))
        {
            return false;
        }

        return (await _enrollments.FindByIdAsync(enrollmentId, cancellationToken))?.UserId == userId;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<CourseCompletionLink>> GetLinksAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(enrollment?.ItemId) || string.IsNullOrEmpty(enrollment.UserId))
        {
            return [];
        }

        var links = new List<CourseCompletionLink>();

        var (_, responses) = await _responses.ListAsync(new SurveyResponseQuery
        {
            ContextRef = LearningSurveyContexts.Evaluation(enrollment.ItemId).ToString(),
            Statuses = [SurveyResponseStatus.Completed],
        }, cancellationToken);

        foreach (var response in responses)
        {
            if (await IsSharedAsync(response, cancellationToken))
            {
                links.Add(new CourseCompletionLink
                {
                    Text = S["What your manager answered"],
                    Url = $"~/s/r/{Uri.EscapeDataString(response.ItemId)}/answers",
                    Icon = "fa-solid fa-comments",
                    Position = 30,
                });
            }
        }

        return links;
    }

    // The manager was told the learner reads it, and the rule still says so.
    private async Task<bool> IsSharedAsync(SurveyResponse response, CancellationToken cancellationToken)
        => string.Equals(SurveyResponseProperties.ReadString(response, EvaluationResponses.SharedProperty), bool.TrueString, StringComparison.OrdinalIgnoreCase)
            && SurveyResponseProperties.ReadString(response, EvaluationResponses.RuleIdProperty) is { Length: > 0 } ruleId
            && await _rules.FindByIdAsync(ruleId, cancellationToken) is { ShareWithLearner: true, Who: EvaluationRespondent.Manager };
}
