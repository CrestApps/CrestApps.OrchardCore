using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Surveys.Controllers;

/// <summary>
/// Admin pages of invitation collectors: settings, who is invited, sending and reminders.
/// </summary>
[Feature(SurveysConstants.Features.Invitations)]
public sealed class SurveyInvitationsController : Controller
{
    private readonly SurveyInvitationStore _invitationStore;
    private readonly SurveyInvitationService _invitations;
    private readonly SurveyInvitationListManager _lists;
    private readonly IEnumerable<IUserAudienceService> _audiences;
    private readonly IEnumerable<ICohortService> _cohorts;
    private readonly IShapeFactory _shapeFactory;
    private readonly ISiteService _siteService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyInvitationsController"/> class.
    /// </summary>
    /// <param name="invitationStore">The invitation store.</param>
    /// <param name="invitations">The invitation service.</param>
    /// <param name="lists">The invitation list manager: who may manage a list, its settings and inviting people.</param>
    /// <param name="audiences">The user audience service, when audiences are on.</param>
    /// <param name="cohorts">The cohort service, when cohorts are on.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The localizer.</param>
    public SurveyInvitationsController(
        SurveyInvitationStore invitationStore,
        SurveyInvitationService invitations,
        SurveyInvitationListManager lists,
        IEnumerable<IUserAudienceService> audiences,
        IEnumerable<ICohortService> cohorts,
        IShapeFactory shapeFactory,
        ISiteService siteService,
        INotifier notifier,
        IHtmlLocalizer<SurveyInvitationsController> htmlLocalizer)
    {
        _invitationStore = invitationStore;
        _invitations = invitations;
        _lists = lists;
        _audiences = audiences;
        _cohorts = cohorts;
        _shapeFactory = shapeFactory;
        _siteService = siteService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the invitations of a collector.
    /// </summary>
    /// <param name="collectorId">The invitation collector.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/invitations/{collectorId}", "SurveyInvitationsIndex")]
    public async Task<IActionResult> Index(string collectorId, PagerParameters pagerParameters)
    {
        var (survey, collector) = await _lists.FindManagedListAsync(User, collectorId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        var site = await _siteService.GetSiteSettingsAsync();
        var pager = new Pager(pagerParameters, site.PageSize);
        var (count, items) = await _invitationStore.PageByCollectorAsync(collector.ItemId, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        return View(new SurveyInvitationsViewModel
        {
            Survey = survey,
            Collector = collector,
            List = new AdminListContext<SurveyInvitation>
            {
                Source = items,
                Pager = await _shapeFactory.PagerAsync(pager, count, new RouteValueDictionary { { "collectorId", collector.ItemId } }),
            },
        });
    }

    /// <summary>
    /// Shows the form of a new invitation collector.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/{surveyId}/invitations/create", "SurveyInvitationsCreate")]
    public async Task<IActionResult> Create(string surveyId)
    {
        var survey = await _lists.FindManagedSurveyAsync(User, surveyId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        return View("Settings", new SurveyInvitationSettingsViewModel
        {
            SurveyId = survey.ItemId,
            SurveyTitle = survey.Title,
            Name = _lists.DefaultName,
        });
    }

    /// <summary>
    /// Creates an invitation collector.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="model">The settings.</param>
    /// <returns>A redirect to the invitations, or the form with errors.</returns>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("surveys/{surveyId}/invitations/create", "SurveyInvitationsCreate")]
    public async Task<IActionResult> CreatePost(string surveyId, SurveyInvitationSettingsViewModel model)
    {
        var survey = await _lists.FindManagedSurveyAsync(User, surveyId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        var settings = ToSettings(model);

        AddErrors(_lists.Validate(settings));

        if (ModelState.IsValid)
        {
            var (collector, errors) = await _lists.CreateAsync(User, survey, settings, HttpContext.RequestAborted);

            if (collector is not null)
            {
                await _notifier.SuccessAsync(H["The invitation list has been created. Invite people to it."]);

                return RedirectToAction(nameof(Invite), new { collectorId = collector.ItemId });
            }

            AddErrors(errors);
        }

        model.SurveyId = survey.ItemId;
        model.SurveyTitle = survey.Title;

        return View("Settings", model);
    }

    /// <summary>
    /// Shows the settings of an invitation collector.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/invitations/{collectorId}/settings", "SurveyInvitationsSettings")]
    public async Task<IActionResult> Settings(string collectorId)
    {
        var (survey, collector) = await _lists.FindManagedListAsync(User, collectorId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        var settings = SurveyInvitationListManager.Read(collector);

        return View(new SurveyInvitationSettingsViewModel
        {
            SurveyId = survey.ItemId,
            SurveyTitle = survey.Title,
            CollectorId = collector.ItemId,
            Name = settings.Name,
            Subject = settings.Subject,
            Message = settings.Message,
            ExpiresAfterDays = settings.ExpiresAfterDays,
            ReminderCount = settings.ReminderCount,
            ReminderEveryDays = settings.ReminderEveryDays,
        });
    }

    /// <summary>
    /// Saves the settings of an invitation collector.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <param name="model">The settings.</param>
    /// <returns>A redirect to the invitations, or the form with errors.</returns>
    [HttpPost]
    [ActionName(nameof(Settings))]
    [Admin("surveys/invitations/{collectorId}/settings", "SurveyInvitationsSettings")]
    public async Task<IActionResult> SettingsPost(string collectorId, SurveyInvitationSettingsViewModel model)
    {
        var (survey, collector) = await _lists.FindManagedListAsync(User, collectorId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        var settings = ToSettings(model);

        AddErrors(_lists.Validate(settings));

        if (ModelState.IsValid)
        {
            var errors = await _lists.SaveSettingsAsync(collector, settings, HttpContext.RequestAborted);

            if (errors.Count == 0)
            {
                await _notifier.SuccessAsync(H["The invitation settings have been saved."]);

                return RedirectToAction(nameof(Index), new { collectorId });
            }

            AddErrors(errors);
        }

        model.SurveyId = survey.ItemId;
        model.SurveyTitle = survey.Title;
        model.CollectorId = collector.ItemId;

        return View(model);
    }

    /// <summary>
    /// Shows the form that invites people.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/invitations/{collectorId}/invite", "SurveyInvitationsInvite")]
    public async Task<IActionResult> Invite(string collectorId)
    {
        var (survey, collector) = await _lists.FindManagedListAsync(User, collectorId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        return View(await BuildInviteAsync(survey, collector, new SurveyInviteViewModel()));
    }

    /// <summary>
    /// Invites users, audience or cohort members, and e-mail addresses.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <param name="model">Who to invite.</param>
    /// <returns>A redirect to the invitations.</returns>
    [HttpPost]
    [ActionName(nameof(Invite))]
    [Admin("surveys/invitations/{collectorId}/invite", "SurveyInvitationsInvite")]
    public async Task<IActionResult> InvitePost(string collectorId, SurveyInviteViewModel model)
    {
        var (survey, collector) = await _lists.FindManagedListAsync(User, collectorId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            return View(await BuildInviteAsync(survey, collector, model));
        }

        var outcome = await _lists.InviteAsync(User, survey, collector, new SurveyInviteRequest
        {
            UserNames = SurveyInvitationListManager.SplitUserNames(model.UserNames),
            Audience = model.Audience,
            CohortId = model.CohortId,
            Emails = SurveyInvitationListManager.SplitEmails(model.Emails),
            SendNow = model.SendNow,
        }, HttpContext.RequestAborted);

        if (outcome.Errors.Count > 0)
        {
            AddErrors(outcome.Errors);

            return View(await BuildInviteAsync(survey, collector, model));
        }

        if (outcome.SecretUnreadable)
        {
            await NotifySecretUnreadableAsync();

            return RedirectToAction(nameof(Index), new { collectorId });
        }

        await _notifier.SuccessAsync(H["{0} people were invited.", outcome.Invited]);

        // Another send was going out (R8-Mi11): people already on the list were left as they were, so their invitations
        // aren't written over with copies older than that send's.
        if (outcome.LeftAsTheyWere > 0)
        {
            await _notifier.WarningAsync(H["{0} people were already on the list and were left as they were, because another send of invitations was going out. Invite them again in a few minutes.", outcome.LeftAsTheyWere]);
        }

        if (outcome.Waiting > 0)
        {
            await _notifier.WarningAsync(H["{0} invitations will be sent later: today's e-mail limit was reached, another send was still going out, or the mail server didn't take them. They go out by themselves with the hourly reminder run.", outcome.Waiting]);
        }

        return RedirectToAction(nameof(Index), new { collectorId });
    }

    /// <summary>
    /// Sends the invitations that were never sent.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <returns>A redirect to the invitations.</returns>
    [HttpPost]
    [Admin("surveys/invitations/{collectorId}/send", "SurveyInvitationsSend")]
    public async Task<IActionResult> Send(string collectorId)
    {
        var (survey, _) = await _lists.FindManagedListAsync(User, collectorId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        try
        {
            var sent = await _invitations.SendPendingAsync(collectorId, HttpContext.RequestAborted);

            if (_invitations.AnotherSendIsGoingOut)
            {
                await _notifier.WarningAsync(H["Nothing was sent: another send of invitations is going out right now. Try again in a few minutes."]);
            }
            else
            {
                await _notifier.SuccessAsync(H["{0} invitations were sent.", sent]);
                await NotifyMailServerFailedAsync();
            }
        }
        catch (SurveyAnonymitySecretUnreadableException)
        {
            await NotifySecretUnreadableAsync();
        }

        return RedirectToAction(nameof(Index), new { collectorId });
    }

    /// <summary>
    /// Reminds everyone invited who has not completed the survey, now.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <returns>A redirect to the invitations.</returns>
    [HttpPost]
    [Admin("surveys/invitations/{collectorId}/remind", "SurveyInvitationsRemind")]
    public async Task<IActionResult> Remind(string collectorId)
    {
        var (survey, _) = await _lists.FindManagedListAsync(User, collectorId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        try
        {
            var sent = await _invitations.RemindAsync(collectorId, force: true, HttpContext.RequestAborted);

            if (_invitations.AnotherSendIsGoingOut)
            {
                await _notifier.WarningAsync(H["{0} reminders were sent. Another send of invitations was going out at the same time, so some people may not have been reminded now; the hourly reminder run reminds them when they are due, or try again in a few minutes.", sent]);
            }
            else
            {
                await _notifier.SuccessAsync(H["{0} reminders were sent.", sent]);
                await NotifyMailServerFailedAsync();
            }
        }
        catch (SurveyAnonymitySecretUnreadableException)
        {
            await NotifySecretUnreadableAsync();
        }

        return RedirectToAction(nameof(Index), new { collectorId });
    }

    // The mail server failing e-mails as in an outage holds the send's other e-mails; the administrator is told why fewer
    // went out than expected. When e-mails of the send went out, the mail server works and only refused some addresses
    // (R8-M2), so that is what the administrator is told instead.
    private async Task NotifyMailServerFailedAsync()
    {
        if (_invitations.MailServerFailed)
        {
            await _notifier.WarningAsync(H["The mail server didn't take the e-mails, so the rest wait. They are tried again with the hourly reminder run."]);
        }
        else if (_invitations.RefusedEmails > 0)
        {
            await _notifier.WarningAsync(H["The mail server refused {0} of the e-mails. They are tried again with the hourly reminder run, and an address it refuses five times is shown as Bounced.", _invitations.RefusedEmails]);
        }
    }

    // An anonymous survey's secret that this server can't read (Data Protection keys that aren't shared) stops the
    // sending; the administrator gets the reason instead of an error page.
    private ValueTask NotifySecretUnreadableAsync()
        => _notifier.ErrorAsync(H["The survey's anonymity secret can't be read on this server, so the invitations could not be sent. Reset it from the survey's Access tab. On a web farm, share the Data Protection keys across servers first, or the other servers will fail the same way."]);

    private async Task<SurveyInviteViewModel> BuildInviteAsync(Survey survey, SurveyCollector collector, SurveyInviteViewModel model)
    {
        model.SurveyId = survey.ItemId;
        model.SurveyTitle = survey.Title;
        model.CollectorId = collector.ItemId;
        model.CollectorName = collector.Name;
        model.Audiences = [new SelectListItem(H["No audience"].Value, string.Empty)];
        model.Cohorts = [new SelectListItem(H["No cohort"].Value, string.Empty)];

        if (_audiences.FirstOrDefault() is { } audiences)
        {
            var everyAudience = await _lists.CanListEveryAudienceAsync(User);
            var own = SurveyAudiences.Own(survey);

            foreach (var audience in (await audiences.ListAsync(HttpContext.RequestAborted)).Where(audience => everyAudience || own.Contains(audience.Name)))
            {
                model.Audiences.Add(new SelectListItem(audience.DisplayName ?? audience.Name, audience.Name, audience.Name == model.Audience));
            }
        }

        if (_cohorts.FirstOrDefault() is { } cohorts && await _lists.CanInviteCohortsAsync(User))
        {
            foreach (var cohort in await cohorts.ListAsync(cancellationToken: HttpContext.RequestAborted))
            {
                model.Cohorts.Add(new SelectListItem(cohort.Name, cohort.CohortId, cohort.CohortId == model.CohortId));
            }
        }

        return model;
    }

    private static SurveyInvitationListSettings ToSettings(SurveyInvitationSettingsViewModel model)
        => new()
        {
            Name = model?.Name,
            Subject = model?.Subject,
            Message = model?.Message,
            ExpiresAfterDays = model?.ExpiresAfterDays,
            ReminderCount = model?.ReminderCount ?? 0,
            ReminderEveryDays = model?.ReminderEveryDays ?? 3,
        };

    // A field the form's own validation already refused (a name left empty) shows that message only.
    private void AddErrors(IEnumerable<SurveyFieldError> errors)
    {
        foreach (var error in errors)
        {
            if (ModelState.GetFieldValidationState(error.Field) != ModelValidationState.Invalid)
            {
                ModelState.AddModelError(error.Field, error.Message);
            }
        }
    }
}
