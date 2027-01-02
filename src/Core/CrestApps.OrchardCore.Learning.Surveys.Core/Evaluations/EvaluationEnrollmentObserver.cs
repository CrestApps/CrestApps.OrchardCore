using System.Globalization;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Schedules the evaluations of a course when a learner completes it, as one follow-up of the enrollment with a step for
/// each day a rule asks at. A completion written without notices, such as by a recipe or an import, schedules none.
/// A completed enrollment never changes its status again, so nothing has to be canceled.
/// </summary>
public sealed class EvaluationEnrollmentObserver : IEnrollmentObserver
{
    private readonly EvaluationRuleMatcher _rules;
    private readonly IFollowUpService _followUps;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationEnrollmentObserver"/> class.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="followUps">The follow-ups.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationEnrollmentObserver(EvaluationRuleMatcher rules, IFollowUpService followUps, ILogger<EvaluationEnrollmentObserver> logger)
    {
        _rules = rules;
        _followUps = followUps;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task CompletedAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.CompletedUtc is not { } completedUtc || string.IsNullOrEmpty(enrollment.UserId))
        {
            return;
        }

        try
        {
            var rules = await _rules.ListForCourseAsync(enrollment.CourseId, cancellationToken);

            if (rules.Count == 0)
            {
                return;
            }

            await _followUps.ScheduleAsync(new FollowUpRequest
            {
                Kind = LearningSurveysConstants.EvaluationFollowUpKind,
                Subject = LearningSurveyContexts.Enrollment(enrollment.ItemId),
                AnchorUtc = completedUtc,
                Recipient = new PartyRef(PartyKinds.User, enrollment.UserId),

                // A follow-up is one per enrollment, so the steps of every rule share it and say here whose they are.
                Data = rules.ToDictionary(rule => rule.ItemId, rule => rule.DaysAfterCompletion.ToString(CultureInfo.InvariantCulture), StringComparer.Ordinal),
                Offsets = [.. rules.Select(rule => rule.DaysAfterCompletion).Distinct().Order().Select(days => TimeSpan.FromDays(days))],
            }, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Asking later about the course must never undo its completion.
            _logger.LogError(exception, "Scheduling the evaluations of the enrollment '{EnrollmentId}' failed.", enrollment.ItemId);
        }
    }
}
