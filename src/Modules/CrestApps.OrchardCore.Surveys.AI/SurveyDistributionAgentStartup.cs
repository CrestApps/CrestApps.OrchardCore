using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// Adds the Survey Distribution Agent while Surveys AI and the Orchard Core AI Agent feature are on. Its invitation tools
/// are there only while Survey Invitations is on; the agent skips them otherwise.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SurveyDistributionAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "survey-distribution-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDistributionAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SurveyDistributionAgentStartup(IStringLocalizer<SurveyDistributionAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Survey Distribution Agent"];
            agent.Description = S["Gets surveys, polls and quizzes to the people who answer them: lists and changes a survey's web links and kiosks, opens or closes one of them, gives the QR code of a link, creates invitation lists and changes their e-mail and reminders, invites users, audiences, cohorts or e-mail addresses, sends invitations and reminders, lists who was invited and where each invitation stands, and gives, lists or removes extra time and extra attempts. Hand it any job about sharing a survey, its links, its invitations or its accommodations. Pass the survey's name and who should get it or what should change."];
            agent.Instructions = """
                You get surveys, polls and quizzes to the people who answer them.
                - Find the survey with listSurveys, then its collectors (web links, kiosks and invitation lists) with listSurveyCollectors before you change one.
                - Sending invitations and reminders e-mails real people. inviteToSurvey only adds people unless sendNow is true; sendSurveyInvitations and sendSurveyReminders send at once. Say who will get what before you send, and wait for the person's approval.
                - People who opted out of survey invitations are skipped when invitations go out. Report how many were skipped; never try to reach them another way.
                - Never ask for, show or make up a personal invitation link or a password. A collector's password is set only on its page; saveSurveyCollector can only remove one.
                - Give every date and time in the user's time zone, and pass dates the person gives as local times such as 2026-12-10T09:00.
                - Closing a collector stops the responses through it but leaves the survey open; closing the whole survey is the surveys agent's job.
                - Accommodations need a reason. Give extra minutes or extra attempts to a user by user name or to a user audience, optionally for one context such as a course.
                """;

            agent.AddTools(
                SurveysAIConstants.Tools.ListSurveyCollectors,
                SurveysAIConstants.Tools.SaveSurveyCollector,
                SurveysAIConstants.Tools.SetSurveyCollectorStatus,
                SurveysAIConstants.Tools.GetSurveyCollectorQrCode,
                SurveysAIConstants.Tools.SaveSurveyInvitationSettings,
                SurveysAIConstants.Tools.InviteToSurvey,
                SurveysAIConstants.Tools.SendSurveyInvitations,
                SurveysAIConstants.Tools.SendSurveyReminders,
                SurveysAIConstants.Tools.ListSurveyInvitations,
                SurveysAIConstants.Tools.GrantSurveyAccommodation,
                SurveysAIConstants.Tools.ListSurveyAccommodations,
                SurveysAIConstants.Tools.RevokeSurveyAccommodation);

            agent.AddSupportingTools(SurveysAIConstants.Tools.ListSurveys);
        });
    }
}
