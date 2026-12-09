using CrestApps.Core.AI;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// Registers the survey distribution tools that need only Surveys: collectors (web links, kiosks and their QR codes) and
/// accommodations, while the Orchard Core AI Agent feature is on.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SurveyDistributionAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDistributionAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SurveyDistributionAIToolsStartup(IStringLocalizer<SurveyDistributionAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListSurveyCollectorsTool>(SurveysAIConstants.Tools.ListSurveyCollectors)
            .WithTitle(S["List Survey Collectors"])
            .WithDescription(S["Lists a survey's web links, kiosks and invitation lists: kind, open or closed, dates, limits, responses and the public link of a web link or kiosk."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<SaveSurveyCollectorTool>(SurveysAIConstants.Tools.SaveSurveyCollector)
            .WithTitle(S["Save Survey Collector"])
            .WithDescription(S["Creates a web link or kiosk for a survey, or changes a collector's name, dates, limits, culture and variables. It can remove a password but never sets one."])
            .WithCategory(S["Surveys"])
            .Selectable();

        // The collectors list asks for a confirmation before it opens or closes a collector; closing one stops the
        // responses that come through it, so the assistant asks for approval too.
        services.AddCoreAITool<SetSurveyCollectorStatusTool>(SurveysAIConstants.Tools.SetSurveyCollectorStatus)
            .WithTitle(S["Set Survey Collector Status"])
            .WithDescription(S["Opens or closes one collector of a survey without closing the survey."])
            .WithCategory(S["Surveys"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<GetSurveyCollectorQrCodeTool>(SurveysAIConstants.Tools.GetSurveyCollectorQrCode)
            .WithTitle(S["Get Survey Collector QR Code"])
            .WithDescription(S["Gives the admin address of a web link or kiosk's QR code image, to download and print."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<GrantSurveyAccommodationTool>(SurveysAIConstants.Tools.GrantSurveyAccommodation)
            .WithTitle(S["Grant Survey Accommodation"])
            .WithDescription(S["Gives a user or a user audience extra minutes, extra attempts or another window on a survey, optionally for one context."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<ListSurveyAccommodationsTool>(SurveysAIConstants.Tools.ListSurveyAccommodations)
            .WithTitle(S["List Survey Accommodations"])
            .WithDescription(S["Lists the extra time, extra attempts and other windows given on a survey, and to whom."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<RevokeSurveyAccommodationTool>(SurveysAIConstants.Tools.RevokeSurveyAccommodation)
            .WithTitle(S["Revoke Survey Accommodation"])
            .WithDescription(S["Removes an accommodation from a survey."])
            .WithCategory(S["Surveys"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Registers the survey invitation tools while the Orchard Core AI Agent and Survey Invitations features are on: the
/// invitation services and pages exist only with Survey Invitations.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent, SurveysConstants.Features.Invitations)]
public sealed class SurveyInvitationsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyInvitationsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SurveyInvitationsAIToolsStartup(IStringLocalizer<SurveyInvitationsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveSurveyInvitationSettingsTool>(SurveysAIConstants.Tools.SaveSurveyInvitationSettings)
            .WithTitle(S["Save Survey Invitation Settings"])
            .WithDescription(S["Creates an invitation list for a survey, or changes its e-mail subject, message, link expiry and reminders."])
            .WithCategory(S["Surveys"])
            .Selectable();

        // Inviting, sending and reminding e-mail people outside the site, so each asks for approval.
        services.AddCoreAITool<InviteToSurveyTool>(SurveysAIConstants.Tools.InviteToSurvey)
            .WithTitle(S["Invite to Survey"])
            .WithDescription(S["Adds users, a user audience, a cohort or e-mail addresses to a survey's invitation list, and sends the invitations now if asked. Opted-out addresses are skipped."])
            .WithCategory(S["Surveys"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<SendSurveyInvitationsTool>(SurveysAIConstants.Tools.SendSurveyInvitations)
            .WithTitle(S["Send Survey Invitations"])
            .WithDescription(S["Sends the invitations of an invitation list that are not sent yet."])
            .WithCategory(S["Surveys"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<SendSurveyRemindersTool>(SurveysAIConstants.Tools.SendSurveyReminders)
            .WithTitle(S["Send Survey Reminders"])
            .WithDescription(S["Reminds everyone on an invitation list who has not completed the survey yet."])
            .WithCategory(S["Surveys"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<ListSurveyInvitationsTool>(SurveysAIConstants.Tools.ListSurveyInvitations)
            .WithTitle(S["List Survey Invitations"])
            .WithDescription(S["Lists the people on an invitation list with whether their invitation was sent, opened, answered or opted out. It never returns their personal links."])
            .WithCategory(S["Surveys"])
            .Selectable();
    }
}
