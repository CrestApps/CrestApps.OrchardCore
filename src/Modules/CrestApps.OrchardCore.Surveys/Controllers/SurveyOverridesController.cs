using CrestApps.Core.Services;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Surveys.Controllers;

/// <summary>
/// The accommodations of a survey: extra time, extra attempts or another window for a person or an audience.
/// </summary>
[Admin]
public sealed class SurveyOverridesController : Controller
{
    private readonly SurveyOverrideEditor _editor;
    private readonly ICatalog<Survey> _surveys;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISurveyAuthorizationService _surveyAuthorization;
    private readonly IEnumerable<IUserAudienceService> _audiences;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyOverridesController"/> class.
    /// </summary>
    /// <param name="editor">Grants and revokes accommodations.</param>
    /// <param name="surveys">The survey store.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="surveyAuthorization">The survey authorization service.</param>
    /// <param name="audiences">The user audience service, when the Audiences feature is on.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The localizer.</param>
    public SurveyOverridesController(
        SurveyOverrideEditor editor,
        ICatalog<Survey> surveys,
        IAuthorizationService authorizationService,
        ISurveyAuthorizationService surveyAuthorization,
        IEnumerable<IUserAudienceService> audiences,
        INotifier notifier,
        IHtmlLocalizer<SurveyOverridesController> htmlLocalizer)
    {
        _editor = editor;
        _surveys = surveys;
        _authorizationService = authorizationService;
        _surveyAuthorization = surveyAuthorization;
        _audiences = audiences;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the accommodations of a survey.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="store">The accommodation store.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("surveys/{surveyId}/overrides", "SurveyOverridesIndex")]
    public async Task<IActionResult> Index(
        string surveyId,
        PagerParameters pagerParameters,
        [FromServices] SurveyOverrideStore store,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        var survey = await _surveys.FindByIdAsync(surveyId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await CanManageAsync(survey))
        {
            return Forbid();
        }

        // A page at a time, and the users named on it are looked up in one query.
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, items) = await store.PageBySurveyAsync(surveyId, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var userLookup = HttpContext.RequestServices.GetRequiredService<ISurveyUserLookup>();
        var userNames = new Dictionary<string, string>(await userLookup.GetUserNamesAsync(items.SelectMany(item => new[] { item.UserId, item.Actor })), StringComparer.Ordinal);

        var rows = items.Select(item => new SurveyOverrideListItem
        {
            Override = item,
            AppliesTo = !string.IsNullOrEmpty(item.UserId)
                ? userNames.GetValueOrDefault(item.UserId) ?? item.UserId
                : H.GetString("Audience {0}", item.AudienceId).Value,
            GrantedBy = string.IsNullOrEmpty(item.Actor) ? null : userNames.GetValueOrDefault(item.Actor),
        }).ToList();

        return View(new SurveyOverridesViewModel
        {
            SurveyId = surveyId,
            SurveyTitle = survey.Title,
            Survey = survey,
            List = new AdminListContext<SurveyOverrideListItem>
            {
                Source = rows,
                Pager = await shapeFactory.PagerAsync(pager, count, new RouteValueDictionary { { "surveyId", surveyId } }),
            },
        });
    }

    /// <summary>
    /// Shows the form that grants an accommodation.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("surveys/{surveyId}/overrides/grant", "SurveyOverridesGrant")]
    public async Task<IActionResult> Grant(string surveyId)
    {
        var survey = await _surveys.FindByIdAsync(surveyId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await CanManageAsync(survey))
        {
            return Forbid();
        }

        return View(await BuildAsync(survey, new GrantSurveyOverrideViewModel()));
    }

    /// <summary>
    /// Grants an accommodation.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="model">The accommodation.</param>
    /// <returns>The list, or the form with errors.</returns>
    [HttpPost]
    [ActionName(nameof(Grant))]
    [Admin("surveys/{surveyId}/overrides/grant", "SurveyOverridesGrant")]
    public async Task<IActionResult> GrantPost(string surveyId, GrantSurveyOverrideViewModel model)
    {
        var survey = await _surveys.FindByIdAsync(surveyId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await CanManageAsync(survey))
        {
            return Forbid();
        }

        var grant = new SurveyOverrideGrant
        {
            UserName = model.UserName,
            AudienceId = model.AudienceId,
            ContextKind = model.ContextKind,
            ContextId = model.ContextId,
            ExtraMinutes = model.ExtraMinutes,
            ExtraAttempts = model.ExtraAttempts,
            Opens = model.Opens,
            Closes = model.Closes,
            Reason = model.Reason,
        };

        foreach (var problem in await _editor.ValidateAsync(grant, HttpContext.RequestAborted))
        {
            ModelState.AddModelError(problem.Field, problem.Message);
        }

        if (!ModelState.IsValid)
        {
            return View(await BuildAsync(survey, model));
        }

        var (granted, errors) = await _editor.GrantAsync(User, survey, grant, HttpContext.RequestAborted);

        if (granted is null)
        {
            // A problem found while saving (not a field the form can fix) is told as a notice, as before.
            foreach (var problem in errors.Where(problem => !string.IsNullOrEmpty(problem.Field)))
            {
                ModelState.AddModelError(problem.Field, problem.Message);
            }

            if (errors.Any(problem => string.IsNullOrEmpty(problem.Field)))
            {
                await _notifier.ErrorAsync(H["The accommodation could not be granted."]);
            }

            return View(await BuildAsync(survey, model));
        }

        await _notifier.SuccessAsync(H["The accommodation has been granted."]);

        return RedirectToAction(nameof(Index), new { surveyId });
    }

    /// <summary>
    /// Revokes an accommodation.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="overrideId">The accommodation.</param>
    /// <returns>The list.</returns>
    [HttpPost]
    [Admin("surveys/{surveyId}/overrides/{overrideId}/revoke", "SurveyOverridesRevoke")]
    public async Task<IActionResult> Revoke(string surveyId, string overrideId)
    {
        var survey = await _surveys.FindByIdAsync(surveyId, HttpContext.RequestAborted);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await CanManageAsync(survey))
        {
            return Forbid();
        }

        if (await _editor.RevokeAsync(User, survey, overrideId, HttpContext.RequestAborted) is not null)
        {
            await _notifier.SuccessAsync(H["The accommodation has been revoked."]);
        }

        return RedirectToAction(nameof(Index), new { surveyId });
    }

    private async Task<GrantSurveyOverrideViewModel> BuildAsync(Survey survey, GrantSurveyOverrideViewModel model)
    {
        model.SurveyId = survey.ItemId;
        model.SurveyTitle = survey.Title;
        model.Audiences = [new SelectListItem(H["No audience"].Value, string.Empty)];

        if (_audiences.FirstOrDefault() is { } audiences)
        {
            foreach (var audience in await audiences.ListAsync(HttpContext.RequestAborted))
            {
                model.Audiences.Add(new SelectListItem(audience.DisplayName ?? audience.Name, audience.Name, audience.Name == model.AudienceId));
            }
        }

        return model;
    }

    private async Task<bool> CanManageAsync(Survey survey)
    {
        if (await _authorizationService.AuthorizeAsync(User, SurveysPermissions.ManageSurveyOverrides))
        {
            return true;
        }

        return await _surveyAuthorization.AuthorizeAsync(User, survey, SurveyOperation.ManageOverrides, HttpContext.RequestAborted);
    }
}
