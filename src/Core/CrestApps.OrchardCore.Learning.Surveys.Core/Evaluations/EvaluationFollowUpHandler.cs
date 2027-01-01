using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Asks the learner, or the learner's manager, about a completed course: it invites them to the survey of each rule whose
/// day it is. The invitation, its opt-outs, reminders and link are those of Survey Invitations.
/// </summary>
public sealed class EvaluationFollowUpHandler : IFollowUpKindHandler
{
    private readonly ICatalog<EvaluationRule> _rules;
    private readonly EnrollmentStore _enrollments;
    private readonly ICourseStructureService _courses;
    private readonly IUserSearchService _users;
    private readonly SurveyStore _surveys;
    private readonly SurveyInvitationStore _invitations;
    private readonly SurveyInvitationService _invitationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationFollowUpHandler"/> class.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="enrollments">The enrollments.</param>
    /// <param name="courses">The courses.</param>
    /// <param name="users">The users.</param>
    /// <param name="surveys">The surveys.</param>
    /// <param name="invitations">The survey invitations.</param>
    /// <param name="invitationService">The service that invites.</param>
    /// <param name="serviceProvider">The services, for Staff, which a site may not have.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public EvaluationFollowUpHandler(
        ICatalog<EvaluationRule> rules,
        EnrollmentStore enrollments,
        ICourseStructureService courses,
        IUserSearchService users,
        SurveyStore surveys,
        SurveyInvitationStore invitations,
        SurveyInvitationService invitationService,
        IServiceProvider serviceProvider,
        IClock clock,
        IStringLocalizer<EvaluationFollowUpHandler> stringLocalizer)
    {
        _rules = rules;
        _enrollments = enrollments;
        _courses = courses;
        _users = users;
        _surveys = surveys;
        _invitations = invitations;
        _invitationService = invitationService;
        _serviceProvider = serviceProvider;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var enrollment = await _enrollments.FindByIdAsync(context.FollowUp.Subject.Id, cancellationToken);

        if (enrollment is not { Status: EnrollmentStatus.Completed })
        {
            return FollowUpStepResult.Stop(S["The learner no longer has this course completed."]);
        }

        var learner = await FindUserAsync(enrollment.UserId, cancellationToken);

        if (learner is null)
        {
            return FollowUpStepResult.Stop(S["The learner's account no longer exists or is turned off."]);
        }

        var invited = new List<string>();
        string skipped = null;

        foreach (var ruleId in RulesOf(context))
        {
            var (error, reason, respondent) = await InviteAsync(ruleId, enrollment, learner, cancellationToken);

            if (error == SurveyErrorCode.Busy)
            {
                // Those invited already have an invitation, so the next try passes over them.
                return FollowUpStepResult.Retry(S["Other survey invitations are being sent."]);
            }

            if (reason is null)
            {
                invited.Add(respondent);
            }
            else
            {
                skipped = reason;
            }
        }

        return invited.Count > 0
            ? FollowUpStepResult.Sent(S["Invited to a survey: {0}.", string.Join(", ", invited.Distinct(StringComparer.Ordinal))])
            : FollowUpStepResult.Skipped(skipped ?? S["No rule asks on this day any more."]);
    }

    private static string[] RulesOf(FollowUpStepContext context)
    {
        var days = ((int)Math.Round(context.Step.Offset.TotalDays)).ToString(CultureInfo.InvariantCulture);

        return context.FollowUp.Data?.Where(pair => pair.Value == days).Select(pair => pair.Key).ToArray() ?? [];
    }

    // Returns who was invited, or why nobody was.
    private async Task<(SurveyErrorCode Error, string Reason, string Respondent)> InviteAsync(string ruleId, Enrollment enrollment, UserSearchResult learner, CancellationToken cancellationToken)
    {
        var rule = await _rules.FindByIdAsync(ruleId, cancellationToken);

        if (rule is not { Enabled: true })
        {
            return (SurveyErrorCode.None, S["The rule was deleted or turned off."], null);
        }

        var survey = string.IsNullOrEmpty(rule.SurveyId) ? null : await _surveys.FindByIdAsync(rule.SurveyId, cancellationToken);

        if (survey is not { Status: SurveyStatus.Open, DeletingUtc: null })
        {
            return (SurveyErrorCode.None, S["The survey of '{0}' is not open.", rule.DisplayText], null);
        }

        var respondent = rule.Who == EvaluationRespondent.Manager ? await FindManagerAsync(learner.UserId, cancellationToken) : learner;

        if (respondent is null)
        {
            return (SurveyErrorCode.None, S["The learner has no manager who can answer."], null);
        }

        var collector = await _invitationService.EnsureCollectorAsync(survey, cancellationToken);

        if (await WasAskedAsync(rule, collector.ItemId, respondent.UserId, enrollment, cancellationToken))
        {
            return (SurveyErrorCode.None, S["'{0}' asked this person already.", rule.DisplayText], null);
        }

        var course = (await _courses.GetCourseAsync(enrollment.CourseId))?.DisplayText ?? enrollment.Completion?.CourseTitle;
        var result = await _invitationService.InviteAsync(
            CreateRequest(rule, survey, collector.ItemId, enrollment, course, learner, respondent),
            cancellationToken);

        return result.Succeeded
            ? (SurveyErrorCode.None, null, NameOf(respondent))
            : (result.Error, S["The invitation of '{0}' could not be created ({1}).", rule.DisplayText, result.Error], null);
    }

    private SurveyInvitationRequest CreateRequest(EvaluationRule rule, Survey survey, string collectorId, Enrollment enrollment, string course, UserSearchResult learner, UserSearchResult respondent)
    {
        var anonymous = SurveyAnonymity.IsAnonymous(survey);
        var learnerName = NameOf(learner);
        var request = new SurveyInvitationRequest
        {
            SurveyId = survey.ItemId,
            CollectorId = collectorId,
            UserId = respondent.UserId,
            Recipient = new PartyRef(PartyKinds.User, respondent.UserId),
            DisplayName = NameOf(respondent),
            Reference = EvaluationReference.For(rule.ItemId, learner.UserId, enrollment.ItemId),

            // The manager reads in the message whom it is about. The answers of an anonymous survey never say it.
            About = rule.Who == EvaluationRespondent.Manager ? S["{0}, {1}", course, learnerName] : course,
            Context = anonymous ? LearningSurveyContexts.Course(enrollment.CourseId) : LearningSurveyContexts.Evaluation(enrollment.ItemId),
        };

        request.Properties[LearningSurveyContexts.CourseIdProperty] = enrollment.CourseId;
        request.Variables[LearningSurveysConstants.CourseVariable] = course;

        if (!anonymous)
        {
            request.Properties[EvaluationResponses.RuleIdProperty] = rule.ItemId;
            request.Variables[LearningSurveysConstants.LearnerVariable] = learnerName;

            if (rule.Who == EvaluationRespondent.Manager)
            {
                // The manager is told before answering, so what they were told holds for this answer whatever the rule says later.
                request.Variables[LearningSurveysConstants.ReadersVariable] = rule.ShareWithLearner
                    ? S["{0} can read your answers.", learnerName]
                    : S["{0} does not see your answers.", learnerName];

                if (rule.ShareWithLearner)
                {
                    request.Properties[EvaluationResponses.SharedProperty] = bool.TrueString;
                }
            }
        }

        return request;
    }

    private async Task<bool> WasAskedAsync(EvaluationRule rule, string collectorId, string respondentId, Enrollment enrollment, CancellationToken cancellationToken)
    {
        var reference = EvaluationReference.For(rule.ItemId, enrollment.UserId, enrollment.ItemId);
        var aboutLearner = EvaluationReference.About(rule.ItemId, enrollment.UserId);
        var since = _clock.UtcNow.AddDays(-rule.MinimumDaysBetween);

        foreach (var invitation in await _invitations.ListForRecipientAsync(collectorId, respondentId, null, null, cancellationToken))
        {
            var asked = SurveyInvitationDetails.Of(invitation)?.Reference;

            // The same completion is never asked about twice: inviting again would replace the link the person has.
            if (string.Equals(asked, reference, StringComparison.Ordinal)
                || (rule.MinimumDaysBetween > 0
                    && invitation.CreatedUtc > since
                    && asked?.StartsWith(aboutLearner, StringComparison.Ordinal) == true))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<UserSearchResult> FindManagerAsync(string learnerId, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow);

        if (_serviceProvider.GetService<IStaffMemberManager>() is not { } staff
            || await staff.FindByUserIdAsync(learnerId, cancellationToken) is not { ManagerId.Length: > 0 } member
            || !member.IsEmployedOn(today))
        {
            return null;
        }

        var manager = await staff.FindByIdAsync(member.ManagerId, cancellationToken);

        return string.IsNullOrEmpty(manager?.UserId) || manager.UserId == learnerId || !manager.IsEmployedOn(today)
            ? null
            : await FindUserAsync(manager.UserId, cancellationToken);
    }

    private async Task<UserSearchResult> FindUserAsync(string userId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(userId)
            ? null
            : (await _users.GetAsync([userId], cancellationToken)).FirstOrDefault(user => user.UserId == userId && user.IsEnabled);

    private static string NameOf(UserSearchResult user)
        => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName : user.DisplayName;
}
